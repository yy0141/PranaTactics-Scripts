using System;
using System.Collections.Generic;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

using PranaTactics.Networking;
using PranaTactics.Unit;

namespace PranaTactics.AI.Operator
{
    /// <summary>
    /// ホストが確定した発話を、同じチームの参加者へPhotonまたはEOSで配送します。
    /// </summary>
    internal sealed class OperatorNoticeTransport : IDisposable, IOnEventCallback
    {
        /// <summary>
        /// Photonのオペレーター通知イベント番号です。
        /// </summary>
        private const byte k_NoticeEventCode = 73;

        /// <summary>
        /// 現在購読しているピア通信サービスです。
        /// </summary>
        private IPeerMessageTransport _peer;

        internal event Action<OperatorNotice> NoticeReceived;

        internal bool HasAuthority => NetworkServiceLocator.Online == null ||
            !NetworkServiceLocator.Online.IsInRoom || NetworkServiceLocator.Online.IsHost;

        /// <summary>
        /// Photonの受信を開始します。
        /// </summary>
        internal OperatorNoticeTransport()
        {
            PhotonNetwork.AddCallbackTarget(this);
        }

        /// <summary>
        /// オンラインサービス変更時にEOSの受信購読を更新します。
        /// </summary>
        internal void Refresh()
        {
            IPeerMessageTransport current = NetworkServiceLocator.Online as IPeerMessageTransport;
            if (ReferenceEquals(current, _peer))
            {
                return;
            }
            if (_peer != null)
            {
                _peer.MessageReceived -= OnPeerMessageReceived;
            }
            _peer = current;
            if (_peer != null)
            {
                _peer.MessageReceived += OnPeerMessageReceived;
            }
        }

        /// <summary>
        /// ローカルへ通知し、同じチームに所属する所有者だけへ配送します。
        /// </summary>
        internal void Broadcast(OperatorNotice notice, UnitManager units)
        {
            if (!HasAuthority)
            {
                return;
            }
            IOnlineService online = NetworkServiceLocator.Online;
            notice.SourceId = online != null ? online.LocalPlayerId : -1;
            NoticeReceived?.Invoke(notice);
            if (online == null || !online.IsInRoom)
            {
                return;
            }

            var recipients = new HashSet<int>();
            foreach (UnitBehavior unit in units.GetAllUnitBehaviors())
            {
                if (unit != null && unit.GetTeamId() == notice.TeamId &&
                    unit.GetOwnerId() != online.LocalPlayerId && unit.GetOwnerId() >= 0)
                {
                    recipients.Add(unit.GetOwnerId());
                }
            }
            if (recipients.Count == 0)
            {
                return;
            }
            string json = JsonUtility.ToJson(notice);
            if (online.Backend == OnlineBackend.Photon)
            {
                int[] actors = new int[recipients.Count];
                recipients.CopyTo(actors);
                PhotonNetwork.RaiseEvent(k_NoticeEventCode, json,
                    new RaiseEventOptions { TargetActors = actors }, SendOptions.SendReliable);
                return;
            }
            foreach (int recipient in recipients)
            {
                online.SendToPlayer(recipient, new NetMessage
                {
                    Type = NetMessageType.OperatorNotice,
                    Json = json,
                    SenderPlayerId = online.LocalPlayerId,
                    TargetPlayerId = recipient
                }, NetworkSendMode.Reliable);
            }
        }

        /// <summary>
        /// Photonの現在のホストから届いた通知だけを受理します。
        /// </summary>
        public void OnEvent(EventData photonEvent)
        {
            if (photonEvent.Code == k_NoticeEventCode && PhotonNetwork.MasterClient != null &&
                photonEvent.Sender == PhotonNetwork.MasterClient.ActorNumber && photonEvent.CustomData is string json)
            {
                Receive(json, photonEvent.Sender);
            }
        }

        /// <summary>
        /// EOSの認証済みホストから届いた通知だけを受理します。
        /// </summary>
        private void OnPeerMessageReceived(NetMessage envelope)
        {
            if (envelope.Type == NetMessageType.OperatorNotice && _peer != null &&
                _peer.IsHostPlayer(envelope.SenderPlayerId))
            {
                Receive(envelope.Json, envelope.SenderPlayerId);
            }
        }

        /// <summary>
        /// 小さな発話DTOを検証し、再送信せず利用側へ渡します。
        /// </summary>
        private void Receive(string json, int senderId)
        {
            if (string.IsNullOrEmpty(json) || json.Length > 2048)
            {
                return;
            }
            try
            {
                OperatorNotice notice = JsonUtility.FromJson<OperatorNotice>(json);
                if (notice != null && notice.SourceId == senderId && notice.Sequence > 0 &&
                    Enum.IsDefined(typeof(OperatorNoticeKind), notice.Kind))
                {
                    NoticeReceived?.Invoke(notice);
                }
            }
            catch (ArgumentException)
            {
                return;
            }
        }

        /// <summary>
        /// すべての通信イベントの購読を解除します。
        /// </summary>
        public void Dispose()
        {
            PhotonNetwork.RemoveCallbackTarget(this);
            if (_peer != null)
            {
                _peer.MessageReceived -= OnPeerMessageReceived;
                _peer = null;
            }
        }
    }
}
