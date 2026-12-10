using System;
using System.Collections.Generic;
using UnityEngine;

using PranaTactics.Core;
using PranaTactics.GameFlow;
using PranaTactics.Networking;
using PranaTactics.Unit;

namespace PranaTactics.UI.Screens
{
    public interface IOnlineCharacterSelectionView
    {
        bool EnableDebug { get; }
        IReadOnlyList<int> PlayerIds { get; }
        bool HasSlot(int playerId);
        void SetRoster(IReadOnlyList<int> playerIds);
        void EnsureLocalSlot(int playerId);
        void RenderCharacter(int playerId, UnitParams character, int slot);
        void SetReadyLocked(bool locked);
        void SetSelected(bool selected);
        void RenderTimer(string time);
        void NotifyTimeEnded();
    }

    /// <summary>
    /// オンライン選択の同期、チーム構成とタイマーを表示から分離します。
    /// </summary>
    public sealed class OnlineCharacterSelectionPresenter
    {
        private readonly IOnlineCharacterSelectionView _view;
        private readonly UnityEngine.Object _context;
        private readonly Dictionary<int, string> _pendingCharacterNames = new();
        private readonly Dictionary<int, string> _appliedCharacterNames = new();
        private Action _unregisterOnlineEvents;
        private readonly UiCountdownPresenter _countdown;
        private float _nextCharacterPollTime;
        private int _lastTeamId = int.MinValue;
        private int _lastPlayerCount = -1;
        private bool _isUiListBuilt;

        public bool IsConnected => _unregisterOnlineEvents != null;

        /// <summary>
        /// 描画先とログの表示先を受け取ります。
        /// </summary>
        public OnlineCharacterSelectionPresenter(IOnlineCharacterSelectionView view, UnityEngine.Object context)
        {
            _view = view ?? throw new ArgumentNullException(nameof(view));
            _context = context;
            _countdown = new UiCountdownPresenter((time, ratio) => _view.RenderTimer(time),
                ended => GameFlowManager.Instance?.SetTimeEnded(ended), _view.NotifyTimeEnded);
        }

        /// <summary>
        /// 選択タイマーを開始します。
        /// </summary>
        public void SetTimer(int durationSeconds)
        {
            _countdown.Set(durationSeconds);
        }

        /// <summary>
        /// 選択タイマーを更新します。
        /// </summary>
        public void Tick(float deltaTime)
        {
            _countdown.Tick(deltaTime);
        }

        /// <summary>
        /// 画面終了時の時間切れ通知を解除します。
        /// </summary>
        public void StopTimer()
        {
            _countdown.Stop();
        }

        /// <summary>
        /// 表示が構築し直された際に、反映済みの記録を破棄します。
        /// </summary>
        public void ClearApplied()
        {
            _appliedCharacterNames.Clear();
        }

        /// <summary>
        /// 表示が完了したキャラクターを記録します。
        /// </summary>
        public void MarkApplied(int playerId, string characterName)
        {
            _appliedCharacterNames[playerId] = characterName;
            _pendingCharacterNames.Remove(playerId);
        }

        /// <summary>
        /// プレイヤーに対応する表示位置を取得します。
        /// </summary>
        private int FindSlot(int playerId)
        {
            for (int index = 0; index < _view.PlayerIds.Count; index++)
            {
                if (_view.PlayerIds[index] == playerId)
                {
                    return index;
                }
            }

            return -1;
        }

        /// <summary>
        /// プレイヤープロパティ変更イベントを購読します。
        /// </summary>
        public void Connect()
        {
            if (_unregisterOnlineEvents != null)
            {
                return;
            }

            var onlineService =
                NetworkServiceLocator.Online;

            if (onlineService == null)
            {
                return;
            }

            onlineService.PlayerPropertiesChanged +=
                HandlePlayerPropertiesChanged;

            _unregisterOnlineEvents =
                () =>
                {
                    onlineService.PlayerPropertiesChanged -=
                        HandlePlayerPropertiesChanged;
                };
        }

        /// <summary>
        /// プレイヤープロパティ変更イベントの購読を解除します。
        /// </summary>
        public void Disconnect()
        {
            _unregisterOnlineEvents?.Invoke();

            _unregisterOnlineEvents =
                null;
        }

        /// <summary>
        /// キャラクター情報の定期確認を行います。
        /// </summary>
        public void Poll(float unscaledTime, float interval)
        {
            if (unscaledTime <
                _nextCharacterPollTime)
            {
                return;
            }

            _nextCharacterPollTime =
                unscaledTime +
                Mathf.Max(
                    0.05f,
                    interval);

            RebuildUiListIfNeeded(
                "Poll");

            RefreshSelections();
        }

        /// <summary>
        /// キャラクターUIを構築できる状態かどうかを判定します。
        /// </summary>
        /// <returns>
        /// オンラインルームとローカルプレイヤーが
        /// 利用可能な場合は<c>true</c>です。
        /// </returns>
        public static bool IsReadyToBuildUI()
        {
            var onlineService =
                NetworkServiceLocator.Online;

            if (onlineService == null ||
                !onlineService.IsInRoom ||
                onlineService.Players == null ||
                onlineService.Players.Count == 0 ||
                onlineService.LocalPlayerId <= 0)
            {
                return false;
            }

            return OnlinePlayerUtility.GetLocalPlayer() !=
                null;
        }

        /// <summary>
        /// チームやプレイヤー構成が変化した場合に、
        /// キャラクターUI一覧を再構築します。
        /// </summary>
        /// <param name="reason">
        /// 再構築確認を行った理由です。
        /// </param>
        private void RebuildUiListIfNeeded(
            string reason)
        {
            var onlineService =
                NetworkServiceLocator.Online;

            if (onlineService == null ||
                !onlineService.IsInRoom ||
                onlineService.Players == null ||
                onlineService.LocalPlayerId <= 0)
            {
                return;
            }

            int localTeamId =
                OnlinePlayerUtility.GetTeamId(
                    onlineService.LocalPlayerId);

            bool requiresRebuild =
                !_isUiListBuilt ||
                _lastTeamId != localTeamId ||
                _lastPlayerCount !=
                onlineService.Players.Count ||
                !_view.HasSlot(
                    onlineService.LocalPlayerId);

            if (!requiresRebuild &&
                localTeamId >= 0)
            {
                foreach (OnlinePlayer player in
                        onlineService.Players)
                {
                    int playerTeamId =
                        OnlinePlayerUtility.GetTeamId(
                            player.PlayerId);

                    if (playerTeamId ==
                            localTeamId &&
                        !_view.HasSlot(
                            player.PlayerId))
                    {
                        requiresRebuild =
                            true;

                        break;
                    }
                }
            }

            if (requiresRebuild)
            {
                RebuildSlots(
                    reason);
            }
        }

        /// <summary>
        /// ローカルプレイヤーと同じチームのプレイヤーに対応する
        /// キャラクターUIスロットを構築します。
        /// </summary>
        /// <param name="reason">
        /// UIを再構築する理由です。
        /// </param>
        public void RebuildSlots(
            string reason)
        {
            var onlineService =
                NetworkServiceLocator.Online;

            if (onlineService == null ||
                onlineService.Players == null)
            {
                return;
            }

            OnlinePlayer localPlayer =
                OnlinePlayerUtility.GetLocalPlayer();

            if (localPlayer == null)
            {
                return;
            }

            var playerIds = new List<int>();

            int localPlayerId =
                onlineService.LocalPlayerId;

            int localTeamId =
                OnlinePlayerUtility.GetTeamId(
                    localPlayerId);

            playerIds.Add(
                localPlayer.PlayerId);

            if (localTeamId >= 0)
            {
                List<OnlinePlayer> teammates =
                    new();

                foreach (OnlinePlayer player in
                        onlineService.Players)
                {
                    if (player.PlayerId ==
                        localPlayerId)
                    {
                        continue;
                    }

                    int playerTeamId =
                        OnlinePlayerUtility.GetTeamId(
                            player.PlayerId);

                    if (playerTeamId ==
                        localTeamId)
                    {
                        teammates.Add(
                            player);
                    }
                }

                teammates.Sort(
                    (left, right) =>
                        left.PlayerId.CompareTo(
                            right.PlayerId));

                foreach (OnlinePlayer teammate in
                        teammates)
                {
                    playerIds.Add(
                        teammate.PlayerId);
                }
            }

            _view.SetRoster(playerIds);

            _lastTeamId =
                localTeamId;

            _lastPlayerCount =
                onlineService.Players.Count;

            _isUiListBuilt =
                true;

            if (_view.EnableDebug)
            {
                Debug.Log(
                    $"{nameof(CharacterSelectUIManager)}: " +
                    "キャラクターUI一覧を構築しました。" +
                    $" Reason={reason}," +
                    $" LocalPlayerId={localPlayerId}," +
                    $" TeamId={localTeamId}," +
                    $" UiCount={_view.PlayerIds.Count}," +
                    $" PlayerCount={onlineService.Players.Count}",
                    _context);
            }
        }

        /// <summary>
        /// プレイヤープロパティ変更通知を処理します。
        /// </summary>
        /// <param name="targetPlayer">
        /// プロパティが変更されたプレイヤーです。
        /// </param>
        /// <param name="changedProperties">
        /// 変更されたプロパティです。
        /// </param>
        private void HandlePlayerPropertiesChanged(
            OnlinePlayer targetPlayer,
            Dictionary<string, object> changedProperties)
        {
            if (targetPlayer == null ||
                changedProperties == null)
            {
                return;
            }

            if (ContainsKeyIgnoreCase(
                    changedProperties,
                    NetworkPropertyKeys.TeamId))
            {
                RebuildSlots(
                    "TeamChanged");

                RefreshSelections();
            }

            if (!ContainsKeyIgnoreCase(
                    changedProperties,
                    NetworkPropertyKeys.CharacterName))
            {
                return;
            }

            if (!targetPlayer.TryGetProperty(
                    NetworkPropertyKeys.CharacterName,
                    out string characterName) ||
                string.IsNullOrWhiteSpace(
                    characterName))
            {
                return;
            }

            int localPlayerId =
                NetworkServiceLocator.Online?
                    .LocalPlayerId ??
                -1;

            TryUpdatePlayer(
                targetPlayer.PlayerId,
                characterName,
                targetPlayer.PlayerId ==
                localPlayerId);
        }

        /// <summary>
        /// 現在キャッシュされているプレイヤーの
        /// キャラクター選択をUIへ反映します。
        /// </summary>
        public void RefreshSelections()
        {
            var onlineService =
                NetworkServiceLocator.Online;

            if (onlineService == null ||
                onlineService.Players == null)
            {
                return;
            }

            foreach (OnlinePlayer player in
                    onlineService.Players)
            {
                if (!player.TryGetProperty(
                        NetworkPropertyKeys.CharacterName,
                        out string characterName) ||
                    string.IsNullOrWhiteSpace(
                        characterName))
                {
                    continue;
                }

                TryUpdatePlayer(
                    player.PlayerId,
                    characterName,
                    player.PlayerId ==
                    onlineService.LocalPlayerId);
            }

            if (_pendingCharacterNames.Count == 0)
            {
                return;
            }

            List<KeyValuePair<int, string>>
                pendingSelections =
                    new(
                        _pendingCharacterNames);

            List<int> appliedPlayerIds =
                new();

            foreach (KeyValuePair<int, string> selection in
                    pendingSelections)
            {
                bool wasApplied =
                    TryUpdatePlayer(
                        selection.Key,
                        selection.Value,
                        selection.Key ==
                        onlineService.LocalPlayerId);

                if (wasApplied)
                {
                    appliedPlayerIds.Add(
                        selection.Key);
                }
            }

            foreach (int playerId in
                    appliedPlayerIds)
            {
                _pendingCharacterNames.Remove(
                    playerId);
            }
        }

        /// <summary>
        /// 指定されたプレイヤーのキャラクター選択をUIへ反映します。
        /// </summary>
        /// <param name="targetPlayerId">
        /// 対象プレイヤーIDです。
        /// </param>
        /// <param name="characterName">
        /// 選択されたキャラクター名です。
        /// </param>
        /// <param name="forceLocal">
        /// チームIDの同期を待たず、ローカルスロットへ
        /// 反映する場合は<c>true</c>です。
        /// </param>
        /// <returns>
        /// UIへの反映が完了した場合は<c>true</c>です。
        /// </returns>
        public bool TryUpdatePlayer(
            int targetPlayerId,
            string characterName,
            bool forceLocal = false)
        {
            string validCharacterName =
                characterName?.Trim() ??
                string.Empty;

            if (targetPlayerId <= 0 ||
                string.IsNullOrEmpty(
                    validCharacterName))
            {
                return false;
            }

            if (_appliedCharacterNames.TryGetValue(
                    targetPlayerId,
                    out string appliedName) &&
                string.Equals(
                    appliedName,
                    validCharacterName,
                    StringComparison.Ordinal))
            {
                return true;
            }

            GameDataRepository repository =
                GameDataRepository.Instance;

            if (repository == null)
            {
                _pendingCharacterNames[
                    targetPlayerId] =
                    validCharacterName;

                return false;
            }

            UnitParams characterData =
                repository.GetCharacterData(
                    validCharacterName);

            if (characterData == null)
            {
                Debug.LogWarning(
                    $"{nameof(CharacterSelectUIManager)}: " +
                    "キャラクターデータが見つかりません。" +
                    $" Character={validCharacterName}",
                    _context);

                return false;
            }

            var onlineService =
                NetworkServiceLocator.Online;

            if (onlineService == null)
            {
                return false;
            }

            int localPlayerId =
                onlineService.LocalPlayerId;

            if (forceLocal ||
                targetPlayerId ==
                localPlayerId)
            {
                _view.EnsureLocalSlot(
                    localPlayerId);

                int localIndex =
                    FindSlot(
                        localPlayerId);

                if (localIndex < 0)
                {
                    return false;
                }

                _view.RenderCharacter(
                    localPlayerId,
                    characterData,
                    localIndex);

                return true;
            }

            int localTeamId =
                OnlinePlayerUtility.GetTeamId(
                    localPlayerId);

            int targetTeamId =
                OnlinePlayerUtility.GetTeamId(
                    targetPlayerId);

            if (localTeamId < 0 ||
                targetTeamId < 0)
            {
                _pendingCharacterNames[
                    targetPlayerId] =
                    validCharacterName;

                return false;
            }

            if (localTeamId !=
                targetTeamId)
            {
                return false;
            }

            if (!_view.HasSlot(
                    targetPlayerId))
            {
                RebuildSlots(
                    "EnsureTeammateSlot");
            }

            int index =
                FindSlot(
                    targetPlayerId);

            if (index < 0)
            {
                _pendingCharacterNames[
                    targetPlayerId] =
                    validCharacterName;

                return false;
            }

            _view.RenderCharacter(
                targetPlayerId,
                characterData,
                index);

            return true;
        }

        /// <summary>
        /// ローカルプレイヤーのキャッシュへ
        /// キャラクター選択とReady解除を反映します。
        /// </summary>
        private static void ApplyLocalSelectionProperties(
            OnlinePlayer localPlayer,
            string characterName)
        {
            if (localPlayer?.Properties == null)
            {
                return;
            }

            localPlayer.Properties[
                NetworkPropertyKeys.CharacterName] =
                characterName;

            localPlayer.Properties[
                NetworkPropertyKeys.Ready] =
                false;

            localPlayer.Properties[
                NetworkPropertyKeys.IsReady] =
                false;

            localPlayer.Properties[
                NetworkPropertyKeys.CanStartGame] =
                false;
        }

        /// <summary>
        /// キャラクター選択時に送信する
        /// プレイヤープロパティを生成します。
        /// </summary>
        private static Dictionary<string, object>
            CreateCharacterSelectionProperties(
                string characterName)
        {
            return new Dictionary<string, object>
            {
                {
                    NetworkPropertyKeys.CharacterName,
                    characterName
                },
                {
                    NetworkPropertyKeys.Ready,
                    false
                },
                {
                    NetworkPropertyKeys.IsReady,
                    false
                },
                {
                    NetworkPropertyKeys.CanStartGame,
                    false
                }
            };
        }

        /// <summary>
        /// Dictionaryに指定されたキーが
        /// 大文字と小文字を無視して含まれているか確認します。
        /// </summary>
        private static bool ContainsKeyIgnoreCase(
            Dictionary<string, object> properties,
            string key)
        {
            if (properties == null ||
                string.IsNullOrEmpty(
                    key))
            {
                return false;
            }

            foreach (string propertyKey in
                    properties.Keys)
            {
                if (string.Equals(
                        propertyKey,
                        key,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// オンラインプレイヤープロパティへ
        /// キャラクター選択を反映します。
        /// </summary>
        public bool TrySelect(
            UnitParams characterData)
        {
            if (characterData == null)
            {
                return false;
            }

            string characterName =
                characterData.UnitName?.Trim() ??
                string.Empty;

            if (string.IsNullOrEmpty(
                    characterName))
            {
                Debug.LogWarning(
                    $"{nameof(CharacterSelectUIManager)}: " +
                    "キャラクター名が空です。",
                    _context);

                return false;
            }

            var onlineService =
                NetworkServiceLocator.Online;

            if (onlineService == null)
            {
                Debug.LogWarning(
                    $"{nameof(CharacterSelectUIManager)}: " +
                    "オンラインサービスが初期化されていません。",
                    _context);

                return false;
            }

            _view.SetReadyLocked(
                false);

            OnlinePlayer localPlayer =
                OnlinePlayerUtility.GetLocalPlayer();

            if (localPlayer != null)
            {
                ApplyLocalSelectionProperties(
                    localPlayer,
                    characterName);

                TryUpdatePlayer(
                    localPlayer.PlayerId,
                    characterName,
                    true);
            }
            else if (onlineService.LocalPlayerId > 0)
            {
                TryUpdatePlayer(
                    onlineService.LocalPlayerId,
                    characterName,
                    true);
            }
            else
            {
                Debug.LogWarning(
                    $"{nameof(CharacterSelectUIManager)}: " +
                    "ローカルプレイヤーIDを取得できません。",
                    _context);

                return false;
            }

            onlineService.SetLocalPlayerProperties(
                CreateCharacterSelectionProperties(
                    characterName));

            if (_view.EnableDebug)
            {
                Debug.Log(
                    $"{nameof(CharacterSelectUIManager)}: " +
                    "キャラクター選択情報を送信しました。" +
                    $" Character={characterName}, Ready=False",
                    _context);
            }

            return true;
        }

        /// <summary>
        /// キャラクター名を使用して
        /// オンラインキャラクター選択を反映します。
        /// </summary>
        /// <param name="characterName">
        /// 選択するキャラクター名です。
        /// </param>
        public void SelectByName(
            string characterName)
        {
            string validCharacterName =
                characterName?.Trim() ??
                string.Empty;

            if (string.IsNullOrEmpty(
                    validCharacterName))
            {
                Debug.LogWarning(
                    $"{nameof(CharacterSelectUIManager)}: " +
                    "キャラクター名が空のため選択できません。",
                    _context);

                return;
            }

            GameDataRepository repository =
                GameDataRepository.Instance;

            if (repository == null)
            {
                Debug.LogWarning(
                    $"{nameof(CharacterSelectUIManager)}: " +
                    $"{nameof(GameDataRepository)}が存在しません。",
                    _context);

                return;
            }

            UnitParams characterData =
                repository.GetCharacterData(
                    validCharacterName);

            if (characterData == null)
            {
                Debug.LogWarning(
                    $"{nameof(CharacterSelectUIManager)}: " +
                    "キャラクターデータが見つかりません。" +
                    $" Character={validCharacterName}",
                    _context);

                return;
            }

            if (TrySelect(
                    characterData))
            {
                _view.SetSelected(
                    true);
            }
        }

    }
}
