using System;
using Photon.Pun;
using UnityEngine;

using PranaTactics.Networking;
using PranaTactics.Unit;

namespace PranaTactics.Board.Networking
{
    /// <summary>
    /// 既存のボード所有権検証を利用し、デコイの要求とホスト確定結果を配送します。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoardDecoyManager), typeof(PhotonView))]
    public sealed class BoardDecoyNetwork : MonoBehaviourPun
    {
        /// <summary>
        /// ゲームルール、既存の所有権境界と受信サービスです。
        /// </summary>
        private BoardDecoyManager _decoys;
        private BoardTrapNetwork _authority;
        private IPeerMessageTransport _eos;
        public bool HasAuthority => _authority != null && _authority.HasAuthority;

        /// <summary>
        /// RPC受信先と所有権境界を取得します。
        /// </summary>
        private void Awake()
        {
            _decoys = GetComponent<BoardDecoyManager>();
            _authority = GetComponent<BoardTrapNetwork>();
            photonView.RefreshRpcMonoBehaviourCache();
            BindService();
        }

        /// <summary>
        /// EOSサービスの切り替えを追従します。
        /// </summary>
        private void Update()
        {
            BindService();
        }

        /// <summary>
        /// サービス購読を重複させず更新します。
        /// </summary>
        private void BindService()
        {
            IPeerMessageTransport service = NetworkServiceLocator.Online as IPeerMessageTransport;
            if (_eos == service)
            {
                return;
            }
            OnDisable();
            _eos = service;
            if (_eos != null)
            {
                _eos.MessageReceived += ReceiveEos;
            }
        }

        /// <summary>
        /// 無効化時にEOS受信を解除します。
        /// </summary>
        private void OnDisable()
        {
            if (_eos != null)
            {
                _eos.MessageReceived -= ReceiveEos;
                _eos = null;
            }
        }

        /// <summary>
        /// 所有者またはAIを管理するホストからの要求か確認します。
        /// </summary>
        internal bool CanControl(UnitBehavior unit, int sender)
        {
            return _authority != null && _authority.CanControlUnit(unit, sender);
        }

        /// <summary>
        /// 生成要求をホストへ送り、オフラインでは直接裁定します。
        /// </summary>
        internal bool Request(BoardDecoyMessage message)
        {
            BindService();
            IOnlineService online = NetworkServiceLocator.Online;
            if (HasAuthority)
            {
                HandleRequest(message, online != null ? online.LocalPlayerId : -1);
                return true;
            }
            string json = JsonUtility.ToJson(message);
            if (online != null && online.Backend == OnlineBackend.Photon && photonView.ViewID > 0)
            {
                photonView.RPC(nameof(ReceiveDecoyRequest), RpcTarget.MasterClient, json);
                return true;
            }
            if (_eos != null)
            {
                foreach (OnlinePlayer player in _eos.Players)
                {
                    if (_eos.IsHostPlayer(player.PlayerId))
                    {
                        SendEos(player.PlayerId, json);
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// 確定結果をローカルへ先に適用し、他の参加者へ同じ結果を配信します。
        /// </summary>
        internal void Broadcast(BoardDecoyMessage message)
        {
            if (!HasAuthority)
            {
                return;
            }
            _decoys.ApplyMessage(message);
            IOnlineService online = NetworkServiceLocator.Online;
            if (online == null || !online.IsInRoom)
            {
                return;
            }
            string json = JsonUtility.ToJson(message);
            if (online.Backend == OnlineBackend.Photon)
            {
                photonView.RPC(nameof(ReceiveDecoyResult), RpcTarget.Others, json);
            }
            else
            {
                BindService();
                foreach (OnlinePlayer player in online.Players)
                {
                    if (player.PlayerId != online.LocalPlayerId)
                    {
                        SendEos(player.PlayerId, json);
                    }
                }
            }
        }

        /// <summary>
        /// Photonが認証した送信者を生成裁定へ渡します。
        /// </summary>
        [PunRPC]
        private void ReceiveDecoyRequest(string json, PhotonMessageInfo info)
        {
            if (HasAuthority && info.Sender != null && TryRead(json, out BoardDecoyMessage message) &&
                IsRequest(message))
            {
                HandleRequest(message, info.Sender.ActorNumber);
            }
        }

        /// <summary>
        /// 認証済みの要求を生成と見破りの裁定へ振り分けます。
        /// </summary>
        private void HandleRequest(BoardDecoyMessage message, int sender)
        {
            if (message.Command == BoardDecoyCommand.RequestDiscovery)
            {
                _decoys.HandleDiscovery(message, sender);
            }
            else if (message.Command == BoardDecoyCommand.Request)
            {
                _decoys.HandleRequest(message, sender);
            }
        }

        /// <summary>
        /// クライアントから受け付ける要求種別か確認します。
        /// </summary>
        private static bool IsRequest(BoardDecoyMessage message)
        {
            return message.Command == BoardDecoyCommand.Request || message.Command == BoardDecoyCommand.RequestDiscovery;
        }

        /// <summary>
        /// Photonの現在のホストが送った確定結果だけを適用します。
        /// </summary>
        [PunRPC]
        private void ReceiveDecoyResult(string json, PhotonMessageInfo info)
        {
            if (info.Sender == PhotonNetwork.MasterClient && TryRead(json, out BoardDecoyMessage message))
            {
                _decoys.ApplyMessage(message);
            }
        }

        /// <summary>
        /// EOSの認証済み送信者とホスト情報で要求と結果を振り分けます。
        /// </summary>
        private void ReceiveEos(NetMessage envelope)
        {
            if (envelope.Type != NetMessageType.BoardDecoy || !TryRead(envelope.Json, out BoardDecoyMessage message))
            {
                return;
            }
            if (IsRequest(message) && HasAuthority)
            {
                HandleRequest(message, envelope.SenderPlayerId);
            }
            else if (!IsRequest(message) && _eos != null && _eos.IsHostPlayer(envelope.SenderPlayerId))
            {
                _decoys.ApplyMessage(message);
            }
        }

        /// <summary>
        /// デコイ専用のReliableメッセージを送ります。
        /// </summary>
        private void SendEos(int player, string json)
        {
            _eos?.SendToPlayer(player, new NetMessage
            {
                Type = NetMessageType.BoardDecoy,
                SenderPlayerId = _eos.LocalPlayerId,
                TargetPlayerId = player,
                Json = json
            }, NetworkSendMode.Reliable);
        }

        /// <summary>
        /// 不正なJSONをゲームルールへ渡さず破棄します。
        /// </summary>
        private static bool TryRead(string json, out BoardDecoyMessage message)
        {
            message = null;
            try
            {
                message = JsonUtility.FromJson<BoardDecoyMessage>(json);
                return message != null && !string.IsNullOrWhiteSpace(message.Id);
            }
            catch (ArgumentException exception)
            {
                Debug.LogWarning("デコイの通信データを解析できません: " + exception.Message);
                return false;
            }
        }
    }
}
