using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

using PranaTactics.Core;
using PranaTactics.GameFlow;
using PranaTactics.Match;
using PranaTactics.Networking;
using PranaTactics.Unit;

namespace PranaTactics.UI.Screens
{
    /// <summary>
    /// キャラクター選択画面のUI、選択状態、タイマーおよび
    /// オンラインプレイヤー間のキャラクター同期を管理します。
    /// </summary>
    /// <remarks>
    /// ローカルプレイヤーと同じチームのプレイヤーに対応する
    /// キャラクター表示スロットを生成し、
    /// プレイヤープロパティに保存されたキャラクター名をUIへ反映します。
    ///
    /// EOSなどでチームIDやプレイヤープロパティの同期が遅れる場合に備え、
    /// イベント通知に加えて一定間隔で状態を再確認します。
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class CharacterSelectUIManager :
        CharacterSelectUIManagerBase, IOnlineCharacterSelectionView
    {
        /// <summary>
        /// キャラクター情報を再確認する既定間隔です。
        /// </summary>
        private const float k_DefaultCharacterPollInterval = 0.25f;

        /// <summary>
        /// キャラクター選択画面の既定制限時間です。
        /// </summary>
        private const int k_DefaultSelectionTime = 60;

        /// <summary>
        /// プレイヤーごとのキャラクター表示情報です。
        /// </summary>
        public sealed class SelectCharacter
        {
            public int PlayerId
            {
                get;
                set;
            }

            public UnitParams CharacterData
            {
                get;
                set;
            }

            public GameObject Model
            {
                get;
                set;
            }

            [Obsolete(
    "Use PlayerId instead.")]
            public int PLAYER_ID
            {
                get
                {
                    return PlayerId;
                }

                set
                {
                    PlayerId = value;
                }
            }

            [Obsolete(
    "Use CharacterData instead.")]
            public UnitParams characterData
            {
                get
                {
                    return CharacterData;
                }

                set
                {
                    CharacterData = value;
                }
            }

            [Obsolete(
    "Use Model instead.")]
            public GameObject model
            {
                get
                {
                    return Model;
                }

                set
                {
                    Model = value;
                }
            }

            public SelectCharacter(
    int playerId)
            {
                PlayerId =
                    playerId;
            }
        }

        /// <summary>
        /// キャラクターの大型画像を管理するUIです。
        /// </summary>
        [Header("Character UI")]
        [SerializeField]
        private SetImage _characterImage;

        /// <summary>
        /// キャラクタータイプのアイコンを管理するUIです。
        /// </summary>
        [SerializeField]
        private SetImage _iconImage;

        /// <summary>
        /// キャラクター名を管理するUIです。
        /// </summary>
        [SerializeField]
        private SetTextMeshProUGUI _characterNameText;

        /// <summary>
        /// キャラクターの3Dプレビューモデルを管理します。
        /// </summary>
        [SerializeField]
        private CharacterModelPreview _characterModelPreview;

        /// <summary>
        /// キャラクター選択画面の残り時間を表示するUIです。
        /// </summary>
        [Header("Timer")]
        [SerializeField]
        private ChangeTextMeshProUGUI _timerText;

        /// <summary>
        /// キャラクター選択画面の初期制限時間です。
        /// </summary>
        [Min(0)]
        [SerializeField]
        private int _initialSelectionTime =
            k_DefaultSelectionTime;

        /// <summary>
        /// ネットワーク上のキャラクター情報を再確認する間隔です。
        /// </summary>
        [Header("Synchronization")]
        [Min(0.05f)]
        [SerializeField]
        private float _characterPollInterval =
            k_DefaultCharacterPollInterval;

        /// <summary>
        /// 状態更新の詳細をログへ出力するかどうかを示します。
        /// </summary>
        [Header("Debug")]
        [SerializeField]
        private bool _enableDebugLogging;

        /// <summary>
        /// プレイヤーIDごとのキャラクター表示情報です。
        /// </summary>
        private readonly Dictionary<int, SelectCharacter>
            _characterUIs = new();

        /// <summary>
        /// UIスロット順に並んだプレイヤーIDです。
        /// </summary>
        private readonly List<int> _playerIds = new();

        /// <summary>
        /// オンラインサービスの初期化を待つコルーチンです。
        /// </summary>
        private Coroutine _onlineRegistrationCoroutine;

        /// <summary>
        /// キャラクターUIの初期化を待つコルーチンです。
        /// </summary>
        private Coroutine _initializationCoroutine;

        private OnlineCharacterSelectionPresenter _presenter;

        public static CharacterSelectUIManager Instance
        {
            get;
            private set;
        }

        public event Action TimeEnded;

        [Obsolete(
    "Use TimeEnded instead.")]
        public event Action OnTimeEnd
        {
            add
            {
                TimeEnded += value;
            }

            remove
            {
                TimeEnded -= value;
            }
        }

        /// <summary>
        /// 基底クラスとオンライン用シングルトン参照を初期化します。
        /// </summary>
        protected override void Awake()
        {
            base.Awake();

            if (!IsPrimaryInstance)
            {
                return;
            }

            Instance =
                this;
            _presenter = new OnlineCharacterSelectionPresenter(this, this);
        }

        /// <summary>
        /// オンラインイベントの登録と
        /// キャラクターUIの初期化待機を開始します。
        /// </summary>
        private void OnEnable()
        {
            if (!IsPrimaryInstance)
            {
                return;
            }

            StartOnlineRegistration();
            StartUiInitialization();
        }

        /// <summary>
        /// キャラクター選択タイマーを開始します。
        /// </summary>
        private void Start()
        {
            if (!IsPrimaryInstance)
            {
                return;
            }

            SetTimer(
                _initialSelectionTime);
        }

        /// <summary>
        /// タイマーとキャラクター同期状態を更新します。
        /// </summary>
        private void Update()
        {
            if (!IsPrimaryInstance)
            {
                return;
            }

            _presenter.Tick(Time.deltaTime);
            _presenter.Poll(Time.unscaledTime, _characterPollInterval);
        }

        /// <summary>
        /// 実行中のコルーチンとオンラインイベント購読を解除します。
        /// </summary>
        private void OnDisable()
        {
            StopInitializationCoroutines();
            _presenter?.Disconnect();
        }

        /// <summary>
        /// タイマーとイベント購読を解除し、
        /// シングルトン参照を解放します。
        /// </summary>
        protected override void OnDestroy()
        {
            StopInitializationCoroutines();
            _presenter?.Disconnect();
            _presenter?.StopTimer();

            if (Instance == this)
            {
                Instance =
                    null;
            }

            base.OnDestroy();
        }

        /// <summary>
        /// 指定されたプレイヤーのキャラクター表示を更新します。
        /// </summary>
        /// <param name="playerId">
        /// 対象プレイヤーIDです。
        /// </param>
        /// <param name="characterData">
        /// 表示するキャラクターデータです。
        /// </param>
        /// <param name="index">
        /// 表示先となるUIスロットのインデックスです。
        /// </param>
        /// <returns>
        /// 生成されたキャラクターモデルです。
        /// </returns>
        public GameObject SetCharacterUI(
            int playerId,
            UnitParams characterData,
            int index)
        {
            if (characterData == null)
            {
                Debug.LogWarning(
                    $"{nameof(CharacterSelectUIManager)}: " +
                    "表示するキャラクターデータがnullです。",
                    this);

                return null;
            }

            if (index < 0)
            {
                Debug.LogWarning(
                    $"{nameof(CharacterSelectUIManager)}: " +
                    "UIスロットのインデックスが不正です。" +
                    $" Index={index}",
                    this);

                return null;
            }

            _characterImage?.SetSprite(
                characterData.PortraitSprite,
                index);

            GameDataRepository repository =
                GameDataRepository.Instance;

            Sprite typeIcon =
                repository != null
                    ? repository.GetIconSprite(
                        characterData.Type.ToString())
                    : null;

            _iconImage?.SetSprite(
                typeIcon,
                index);

            _characterNameText?.SetText(
                characterData.UnitName,
                index);

            if (_characterModelPreview == null)
            {
                return null;
            }

            return _characterModelPreview.GenerateCharacter(
                characterData.ModelPrefab,
                index);
        }

        /// <summary>
        /// オンラインサービスの生成待機を開始します。
        /// </summary>
        private void StartOnlineRegistration()
        {
            if (_onlineRegistrationCoroutine != null ||
                _presenter.IsConnected)
            {
                return;
            }

            _onlineRegistrationCoroutine =
                StartCoroutine(
                    RegisterOnlineEventsWhenReady());
        }

        /// <summary>
        /// キャラクターUIの初期化待機を開始します。
        /// </summary>
        private void StartUiInitialization()
        {
            if (_initializationCoroutine != null)
            {
                return;
            }

            _initializationCoroutine =
                StartCoroutine(
                    WaitAndInitialize());
        }

        /// <summary>
        /// オンラインサービスが利用可能になるまで待機し、
        /// プレイヤープロパティ変更イベントを購読します。
        /// </summary>
        private IEnumerator RegisterOnlineEventsWhenReady()
        {
            while (isActiveAndEnabled &&
                NetworkServiceLocator.Online == null)
            {
                yield return null;
            }

            _onlineRegistrationCoroutine =
                null;

            if (!isActiveAndEnabled)
            {
                yield break;
            }

            _presenter.Connect();
        }

        /// <summary>
        /// UIを構築できる状態になるまで待機し、
        /// プレイヤー一覧とキャラクター選択を反映します。
        /// </summary>
        private IEnumerator WaitAndInitialize()
        {
            while (isActiveAndEnabled &&
                !OnlineCharacterSelectionPresenter.IsReadyToBuildUI())
            {
                yield return null;
            }

            _initializationCoroutine =
                null;

            if (!isActiveAndEnabled)
            {
                yield break;
            }

            _presenter.RebuildSlots("Initial");

            _presenter.RefreshSelections();
        }

        /// <summary>
        /// 実行中の初期化コルーチンを停止します。
        /// </summary>
        private void StopInitializationCoroutines()
        {
            if (_onlineRegistrationCoroutine != null)
            {
                StopCoroutine(
                    _onlineRegistrationCoroutine);

                _onlineRegistrationCoroutine =
                    null;
            }

            if (_initializationCoroutine != null)
            {
                StopCoroutine(
                    _initializationCoroutine);

                _initializationCoroutine =
                    null;
            }
        }

        /// <summary>
        /// 指定されたプレイヤーに対応する
        /// キャラクターUIスロットを追加します。
        /// </summary>
        /// <param name="playerId">
        /// 追加するプレイヤーIDです。
        /// </param>
        private void AddCharacterSlot(
            int playerId)
        {
            if (playerId <= 0 ||
                _characterUIs.ContainsKey(
                    playerId))
            {
                return;
            }

            _characterUIs.Add(
                playerId,
                new SelectCharacter(
                    playerId));

            _playerIds.Add(
                playerId);
        }

        /// <summary>
        /// 現在のキャラクターUIスロットと
        /// プレビューモデルを消去します。
        /// </summary>
        private void ClearCharacterSlots()
        {
            for (int index = 0;
                index < _playerIds.Count;
                index++)
            {
                _characterImage?.HideImage(
                    index);

                _iconImage?.HideImage(
                    index);

                _characterNameText?.HideText(
                    index);
            }

            _characterModelPreview?.ClearCharacters();

            _characterUIs.Clear();
            _playerIds.Clear();
            _presenter.ClearApplied();
        }

        /// <summary>
        /// ローカルプレイヤーのUIスロットが存在することを保証します。
        /// </summary>
        /// <param name="localPlayerId">
        /// ローカルプレイヤーIDです。
        /// </param>
        private void EnsureLocalCharacterSlot(
            int localPlayerId)
        {
            if (localPlayerId <= 0)
            {
                return;
            }

            if (!_characterUIs.ContainsKey(
                    localPlayerId))
            {
                _presenter.RebuildSlots("EnsureLocalSlot");
            }

            if (!_characterUIs.ContainsKey(
                    localPlayerId))
            {
                _characterUIs.Add(
                    localPlayerId,
                    new SelectCharacter(
                        localPlayerId));
            }

            int currentIndex =
                _playerIds.IndexOf(
                    localPlayerId);

            if (currentIndex == 0)
            {
                return;
            }

            if (currentIndex > 0)
            {
                _playerIds.RemoveAt(
                    currentIndex);
            }

            _playerIds.Insert(
                0,
                localPlayerId);
        }

        /// <summary>
        /// 指定されたプレイヤーのキャラクターUIを更新し、
        /// 適用済み情報を保存します。
        /// </summary>
        private void UpdateCharacterUI(
            int playerId,
            UnitParams characterData,
            int index)
        {
            GameObject model =
                SetCharacterUI(
                    playerId,
                    characterData,
                    index);

            _characterUIs[
                playerId] =
                new SelectCharacter(
                    playerId)
                {
                    CharacterData =
                        characterData,

                    Model =
                        model
                };

            _presenter.MarkApplied(playerId, characterData.UnitName);

            if (_enableDebugLogging)
            {
                Debug.Log(
                    $"{nameof(CharacterSelectUIManager)}: " +
                    "キャラクターUIを更新しました。" +
                    $" PlayerId={playerId}," +
                    $" Character={characterData.UnitName}," +
                    $" Index={index}",
                    this);
            }
        }

        /// <summary>
        /// 選択タイマーをPresenterへ通知します。
        /// </summary>
        public void SetTimer(int durationSeconds)
        {
            _presenter.SetTimer(durationSeconds);
        }

        /// <summary>
        /// 選択入力をPresenterへ渡します。
        /// </summary>
        protected override bool TryApplyCharacterSelection(UnitParams characterData)
        {
            return _presenter.TrySelect(characterData);
        }

        /// <summary>
        /// 名前による選択入力をPresenterへ渡します。
        /// </summary>
        public void SendSelectCharacter(string characterName)
        {
            _presenter.SelectByName(characterName);
        }

        bool IOnlineCharacterSelectionView.EnableDebug => _enableDebugLogging;
        IReadOnlyList<int> IOnlineCharacterSelectionView.PlayerIds => _playerIds;

        /// <summary>
        /// 部品の表示枠の存在を返します。
        /// </summary>
        bool IOnlineCharacterSelectionView.HasSlot(int playerId)
        {
            return _characterUIs.ContainsKey(playerId);
        }

        /// <summary>
        /// Presenterが決定した順序で表示枠を構成します。
        /// </summary>
        void IOnlineCharacterSelectionView.SetRoster(IReadOnlyList<int> playerIds)
        {
            ClearCharacterSlots();
            foreach (int playerId in playerIds)
            {
                AddCharacterSlot(playerId);
            }
        }

        /// <summary>
        /// ローカルプレイヤー用の表示枠を確保します。
        /// </summary>
        void IOnlineCharacterSelectionView.EnsureLocalSlot(int playerId)
        {
            EnsureLocalCharacterSlot(playerId);
        }

        /// <summary>
        /// 決定した表示データを描画します。
        /// </summary>
        void IOnlineCharacterSelectionView.RenderCharacter(int playerId, UnitParams character, int slot)
        {
            UpdateCharacterUI(playerId, character, slot);
        }

        /// <summary>
        /// 共通の選択状態へ確定通知を渡します。
        /// </summary>
        void IOnlineCharacterSelectionView.SetReadyLocked(bool locked)
        {
            SetReadySelectionLocked(locked);
        }

        /// <summary>
        /// 共通の選択状態へ選択通知を渡します。
        /// </summary>
        void IOnlineCharacterSelectionView.SetSelected(bool selected)
        {
            SetCharacterSelected(selected);
        }

        /// <summary>
        /// 残り時間を描画します。
        /// </summary>
        void IOnlineCharacterSelectionView.RenderTimer(string time)
        {
            _timerText?.SetText(time);
        }

        /// <summary>
        /// 既存の時間切れ通知を発火します。
        /// </summary>
        void IOnlineCharacterSelectionView.NotifyTimeEnded()
        {
            TimeEnded?.Invoke();
        }

#if UNITY_EDITOR
        /// <summary>
        /// Inspectorに設定された値を有効範囲へ補正します。
        /// </summary>
        private void OnValidate()
        {
            _initialSelectionTime =
                Mathf.Max(
                    0,
                    _initialSelectionTime);

            _characterPollInterval =
                Mathf.Max(
                    0.05f,
                    _characterPollInterval);
        }
#endif
    }
}
