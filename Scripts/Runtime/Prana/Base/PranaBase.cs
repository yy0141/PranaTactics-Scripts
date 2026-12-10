using System;
using System.Collections.Generic;
using UnityEngine;

using PranaTactics.Audio;
using PranaTactics.Board;
using PranaTactics.Combat;
using PranaTactics.Pranam;
using PranaTactics.Unit;

namespace PranaTactics.Prana
{
    /// <summary>
    /// プラーナムによって生成される弾、近接攻撃および
    /// シールドなどのプラーナに共通する基底クラスです。
    /// </summary>
    /// <remarks>
    /// プラーナの所有者情報、生成コンテキストおよび
    /// 効果音要求に関する共通処理を提供します。
    ///
    /// ネットワーク通信は<see cref="PranamBehavior"/>と
    /// <see cref="Pranam.Networking.IPranamNetwork"/>が担当するため、
    /// このクラスはPhotonへ直接依存しません。
    /// </remarks>
    public abstract class PranaBase : MonoBehaviour
    {
        private float _palmLaunchAt;
        private Renderer[] _palmRenderers;
        private bool[] _palmHidden;
        private Collider _palmCollider;
        private bool _palmColliderWasEnabled;
        private Transform _palmOwner;
        private Vector3 _palmOwnerPosition;
        /// <summary>
        /// 手元で発射を待つAIの弾に割り当てた移動制御です。
        /// </summary>
        private AiDelayedLaunchGuard _palmLaunchGuard;

        protected bool HasPendingPalmLaunch => _palmRenderers != null;

        /// <summary>
        /// このPranaの固定性能を定義する兵装データです。
        /// </summary>
        [SerializeField]
        private PranamData _pranamData;

        /// <summary>
        /// 同じPrefabを共有する別兵装の固定設定です。
        /// </summary>
        [SerializeField]
        private PranamData[] _alternativePranamData = Array.Empty<PranamData>();

        protected PranamData Definition => _pranamData;

        /// <summary>
        /// Prefabの設定から発射時の性能を確定し、送信可能な生成情報を返します。
        /// </summary>
        /// <remarks>
        /// 通常生成と罠への即時防御で、所有Unitの倍率を生成時に確定します。
        /// 通信で受信した生成情報は確定済みの性能を使用します。
        /// </remarks>
        /// <param name="generation">
        /// 固定設定の識別子と発射ごとの所有者、対象および位置です。
        /// </param>
        /// <param name="attackDivisionCount">
        /// 射出弾の合計威力を分配する弾数です。
        /// </param>
        /// <param name="snapshot">
        /// 発射時の性能を確定した通信用の生成情報です。
        /// </param>
        /// <returns>
        /// 固定設定を取得して性能を確定できた場合は<c>true</c>です。
        /// </returns>
        internal bool TryCreateSpawnSnapshot(
            PranamContext generation,
            int attackDivisionCount,
            out PranamContext snapshot)
        {
            snapshot = null;
            if (generation == null || attackDivisionCount < 1)
            {
                return false;
            }

            PranamData data = _pranamData;
            if (data == null || data.name != generation.DefinitionId)
            {
                data = null;
                foreach (PranamData alternative in _alternativePranamData ?? Array.Empty<PranamData>())
                {
                    if (alternative != null && alternative.name == generation.DefinitionId)
                    {
                        data = alternative;
                        break;
                    }
                }
            }

            if (data == null)
            {
                Debug.LogError($"Pranaの固定設定が登録されていません。DefinitionId={generation.DefinitionId}", this);
                return false;
            }

            float cellSpacing = 1.0f;
            if (data is AttackerPranamData)
            {
                BoardManager board = BoardManager.Instance;
                if (board == null)
                {
                    Debug.LogError("近接射程の計算に必要なボードがありません。", this);
                    return false;
                }

                cellSpacing = board.CellsToDistance(1.0f);
            }

            UnitManager units = UnitManager.Instance;
            float weaponPowerMultiplier = units != null && units.TryGetUnit(generation.PlayerId, out UnitBehavior owner)
                ? owner.GetUnitStatus()?.WeaponPowerMultiplier ?? 1.0f
                : 1.0f;
            snapshot = PranaSpawnSettings.CreateSnapshot(
                data,
                generation,
                attackDivisionCount,
                cellSpacing,
                weaponPowerMultiplier);
            snapshot.SourceControl = generation.SourceControl >= 0 ? generation.SourceControl :
                units == null ? -1 : units.IsAIControlledUnit(generation.PlayerId) ? 0 : 1;
            return true;
        }

        /// <summary>
        /// 接触先に応じた兵装固有の効果音を要求します。
        /// </summary>
        /// <remarks>
        /// 敵Unitへの接触音は、確定したダメージ結果によるFeedbackの確認音と併せて再生します。
        /// シールド接触音はシールド側が担当します。
        /// </remarks>
        protected virtual void RequestHitSound(Collider hitCollider)
        {
            bool isUnit = hitCollider != null &&
                hitCollider.GetComponentInParent<PranaBase>() == null &&
                hitCollider.GetComponentInParent<UnitBehavior>() != null;

            bool isShield = hitCollider != null &&
                hitCollider.GetComponentInParent<ShieldPranaBase>() != null;
            if (isUnit)
            {
                if (!IsOwnerOrAllyCollider(hitCollider))
                {
                    RequestPranaSound(PranamSoundEvent.UnitHit, transform.position);
                }
            }
            else if (!isShield)
            {
                RequestPranaSound(PranamSoundEvent.Hit, transform.position);
            }
        }

        /// <summary>
        /// 有効なプレイヤーIDが存在しないことを表す値です。
        /// </summary>
        private const int k_InvalidPlayerId = -1;

        /// <summary>
        /// 有効なプラーナIDが存在しないことを表す値です。
        /// </summary>
        private const int k_InvalidPranaId = -1;

        /// <summary>
        /// 命中位置を内包するシールドを検索する球の半径です。
        /// </summary>
        private const float k_ContainingShieldSearchRadius = 0.001f;

        /// <summary>
        /// このプラーナの生成、命中、破棄および
        /// 効果音同期を管理するコンポーネントです。
        /// </summary>
        private PranamBehavior _pranamBehavior;

        /// <summary>
        /// 生成情報から複製した、このプラーナだけが所有する実行状態です。
        /// </summary>
        private PranamContext _runtimeState;

        /// <summary>
        /// このプラーナの初期化が完了しているかどうかを示します。
        /// </summary>
        private bool _isInitialized;

        protected PranamBehavior PranamBehavior
        {
            get
            {
                return _pranamBehavior;
            }
        }

        public int SourcePranamNumber => _runtimeState != null ? _runtimeState.PranamNumber : -1;

        protected PranamContext Context
        {
            get
            {
                return _runtimeState;
            }
        }

        public bool IsInitialized
        {
            get
            {
                return _isInitialized;
            }
        }

        public int OwnerPlayerId
        {
            get
            {
                return Context != null
                    ? Context.PlayerId
                    : k_InvalidPlayerId;
            }
        }

        public int SourceControl => Context != null ? Context.SourceControl : -1;

        public int PranaId
        {
            get
            {
                return Context != null
                    ? Context.Id
                    : k_InvalidPranaId;
            }
        }

        public bool IsMain
        {
            get
            {
                return Context != null &&
                    Context.IsMain;
            }
        }

        /// <summary>
        /// このプラーナを管理するコンポーネントと
        /// 生成コンテキストを設定します。
        /// </summary>
        /// <param name="pranamBehavior">
        /// プラーナの生成、命中、破棄および
        /// 効果音同期を管理するコンポーネントです。
        /// </param>
        /// <param name="context">
        /// プラーナの所有者、性能および対象情報です。
        /// </param>
        public virtual void Initialize(
            PranamBehavior pranamBehavior,
            PranamContext context)
        {
            RestorePalmLaunch();
            _isInitialized = false;
            _pranamBehavior = null;
            _runtimeState = null;

            if (pranamBehavior == null)
            {
                Debug.LogError(
                    $"{nameof(PranaBase)}: " +
                    $"{nameof(pranamBehavior)}が設定されていません。",
                    this);

                return;
            }

            if (context == null)
            {
                Debug.LogError(
                    $"{nameof(PranaBase)}: " +
                    $"{nameof(PranamContext)}が設定されていません。",
                    this);

                return;
            }

            _pranamBehavior =
                pranamBehavior;

            _runtimeState =
                context.CreateSnapshot();

            _isInitialized = true;

            OnInitialized();
            PreparePalmLaunch();
        }

        /// <summary>
        /// 手を伸ばしてから弾を表示し、短い生成表示の後に飛行と命中判定を開始します。
        /// </summary>
        protected bool IsPalmLaunchPending()
        {
            if (_palmRenderers == null)
            {
                return false;
            }
            if (_palmOwner != null)
            {
                Vector3 ownerPosition = _palmOwner.position;
                transform.position += ownerPosition - _palmOwnerPosition;
                _palmOwnerPosition = ownerPosition;
            }
            if (Time.time >= _palmLaunchAt - ShooterAttackTiming.k_PalmGenerationSeconds)
            {
                RestorePalmRenderers();
            }
            if (Time.time < _palmLaunchAt)
            {
                UpdatePalmLaunchProtection();
                return true;
            }
            RestorePalmLaunch();
            return false;
        }

        private void RestorePalmRenderers()
        {
            for (int i = 0; i < _palmRenderers.Length; i++)
            {
                if (_palmRenderers[i] != null)
                {
                    _palmRenderers[i].forceRenderingOff = _palmHidden[i];
                }
            }
        }

        private void RestorePalmLaunch()
        {
            _palmLaunchGuard?.ReleaseProjectile();
            _palmLaunchGuard = null;
            if (_palmRenderers != null)
            {
                RestorePalmRenderers();
            }
            if (_palmCollider != null)
            {
                _palmCollider.enabled = _palmColliderWasEnabled;
            }
            _palmRenderers = null;
            _palmHidden = null;
            _palmCollider = null;
            _palmOwner = null;
        }

        /// <summary>
        /// 構え中の弾が破棄された場合にも、発射待ちの停止を解除します。
        /// </summary>
        protected virtual void OnDestroy()
        {
            RestorePalmLaunch();
        }

        /// <summary>
        /// 手元からの発射位置が歩行で壁に隠れる場合に射線を維持します。
        /// </summary>
        private void UpdatePalmLaunchProtection()
        {
            float remaining = _palmLaunchAt - Time.time;
            if (_palmLaunchGuard == null || !_palmLaunchGuard.TryPredictDisplacement(remaining, out Vector3 displacement))
            {
                return;
            }

            Vector3 target = PalmShotPresentation.ResolveTarget(_palmOwner, Context.TargetPlayerId);
            _palmLaunchGuard.PreserveLane(transform.position, displacement, target,
                AiProjectileClearance.GetProbeRadius(_palmCollider), remaining);
        }

        /// <summary>
        /// 通信された発射情報から、本人と他のクライアントで手の構えを開始します。
        /// </summary>
        private void PreparePalmLaunch()
        {
            if (!Context.UsesPalmShot || UnitManager.Instance == null ||
                !UnitManager.Instance.TryGetUnit(Context.PlayerId, out UnitBehavior owner) || owner.MicroUnitBehavior == null)
            {
                return;
            }
            MicroUnitBehavior micro = owner.MicroUnitBehavior;
            if (!micro.TryGetComponent(out PalmShotPresentation presentation))
            {
                presentation = micro.gameObject.AddComponent<PalmShotPresentation>();
            }
            float wait = presentation.Register(owner, Context);
            if (wait <= 0.0f)
            {
                return;
            }
            _palmLaunchAt = Time.time + wait;
            _palmOwner = micro.transform;
            _palmOwnerPosition = _palmOwner.position;
            _palmRenderers = GetComponentsInChildren<Renderer>(true);
            _palmHidden = new bool[_palmRenderers.Length];
            for (int i = 0; i < _palmRenderers.Length; i++)
            {
                _palmHidden[i] = _palmRenderers[i].forceRenderingOff;
                _palmRenderers[i].forceRenderingOff = true;
            }
            _palmCollider = GetComponent<Collider>();
            if (_palmCollider != null)
            {
                _palmColliderWasEnabled = _palmCollider.enabled;
                _palmCollider.enabled = false;
            }
            if (SourceControl == 0 && Definition is GunnerPranamData)
            {
                _palmLaunchGuard = micro.RegisterAiDelayedLaunch(Context.SoundGroupId, IsMain);
                UpdatePalmLaunchProtection();
            }
        }

        /// <summary>
        /// 基底クラスによる初期化が完了した後に呼び出されます。
        /// </summary>
        /// <remarks>
        /// 派生クラス固有の初期位置、進行方向または
        /// パラメータを設定する場合にオーバーライドします。
        /// </remarks>
        protected virtual void OnInitialized()
        {
        }

        /// <summary>
        /// ボードなどが所有する永続プラーナを、ユニットに属する管理コンポーネントから独立して初期化します。
        /// </summary>
        protected void InitializeIndependentPrana(PranamContext context)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            _isInitialized = false;
            _pranamBehavior = null;
            _runtimeState = context.CreateSnapshot();
            _isInitialized = true;
            OnInitialized();
        }

        /// <summary>
        /// このプラーナの現在の耐久値を取得します。
        /// </summary>
        /// <returns>
        /// デフォルトでは生成コンテキストの攻撃力を返します。
        /// シールドなど、個別の耐久値を持つクラスでは
        /// このメソッドをオーバーライドします。
        /// </returns>
        public virtual float GetPranaHealth()
        {
            if (Context == null)
            {
                return 0.0f;
            }

            return Mathf.Max(
                0.0f,
                Context.Attack);
        }

        /// <summary>
        /// 指定された効果音を現在のプラーナの向きで再生するよう
        /// プラーナム管理コンポーネントへ要求します。
        /// </summary>
        /// <param name="soundEvent">
        /// 再生するプラーナムサウンドイベントです。
        /// </param>
        /// <param name="position">
        /// 効果音を再生するワールド座標です。
        /// </param>
        protected void RequestPranaSound(
            PranamSoundEvent soundEvent,
            Vector3 position)
        {
            RequestPranaSound(
                soundEvent,
                position,
                transform.forward);
        }

        /// <summary>
        /// 指定された位置と方向で効果音を再生するよう
        /// プラーナム管理コンポーネントへ要求します。
        /// </summary>
        /// <param name="soundEvent">
        /// 再生するプラーナムサウンドイベントです。
        /// </param>
        /// <param name="position">
        /// 効果音を再生するワールド座標です。
        /// </param>
        /// <param name="forward">
        /// 3Dサウンドの向きとして使用する前方ベクトルです。
        /// </param>
        protected void RequestPranaSound(
            PranamSoundEvent soundEvent,
            Vector3 position,
            Vector3 forward)
        {
            if (!_isInitialized ||
                PranamBehavior == null ||
                Context == null)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(
                    Context.SoundProfileId))
            {
                return;
            }

            Vector3 soundForward =
                NormalizeDirection(
                    forward);

            PranamBehavior.RequestPranamSoundByProfileId(
                Context.SoundProfileId,
                soundEvent,
                position,
                soundForward);
        }

        /// <summary>
        /// 指定されたColliderがこのプラーナの
        /// 所有者または味方チームに属するか判定します。
        /// </summary>
        /// <param name="hitCollider">
        /// 所有関係を確認するColliderです。
        /// </param>
        /// <returns>
        /// 所有者自身または味方のColliderの場合は
        /// <c>true</c>です。
        /// </returns>
        protected bool IsOwnerOrAllyCollider(
            Collider hitCollider)
        {
            return IsOwnerOrAllyPlayer(GetColliderPlayerId(hitCollider));
        }

        /// <summary>
        /// 攻撃者自身のユニットまたはシールドへの接触か判定します。
        /// </summary>
        /// <returns>
        /// 有効な所有者IDが一致する場合は<c>true</c>です。
        /// </returns>
        protected bool IsOwnerCollider(Collider hitCollider)
        {
            return OwnerPlayerId >= 0 && GetColliderPlayerId(hitCollider) == OwnerPlayerId;
        }

        /// <summary>
        /// 子Colliderからシールドまたはユニットの所有者IDを取得します。
        /// </summary>
        private static int GetColliderPlayerId(Collider hitCollider)
        {
            if (hitCollider == null)
            {
                return k_InvalidPlayerId;
            }

            ShieldPranaBase shield =
                hitCollider.GetComponentInParent<ShieldPranaBase>();

            if (shield != null &&
                shield.OwnerPlayerId >= 0)
            {
                return shield.OwnerPlayerId;
            }

            IDamageable damageable =
                hitCollider.GetComponentInParent<IDamageable>();

            if (damageable != null &&
                damageable.PlayerId >= 0)
            {
                return damageable.PlayerId;
            }

            UnitBehavior unitBehavior =
                hitCollider.GetComponentInParent<UnitBehavior>();

            return unitBehavior != null ? unitBehavior.PlayerId : k_InvalidPlayerId;
        }

        /// <summary>
        /// 命中位置を内包する全方位シールドを取得します。
        /// </summary>
        /// <remarks>
        /// 球の内部から開始するRaycastでは球面を検出できないため、
        /// 高速弾が球面を越えて本体へ接触した場合をOverlapで補正します。
        /// </remarks>
        /// <param name="targetPlayerId">
        /// 防御対象のプレイヤーIDです。
        /// </param>
        /// <param name="position">
        /// ユニットへの命中位置です。
        /// </param>
        /// <param name="projectileDirection">
        /// 弾の進行方向です。
        /// </param>
        /// <param name="layerMask">
        /// シールドColliderの検索対象レイヤーです。
        /// </param>
        /// <param name="processedShieldIds">
        /// この弾が既にダメージを適用したシールドIDです。
        /// </param>
        /// <param name="shield">
        /// 取得された全方位シールドです。
        /// </param>
        /// <returns>
        /// 対象所有者の未処理シールドに命中位置が含まれる場合は<c>true</c>です。
        /// </returns>
        protected bool TryGetContainingShield(
            int targetPlayerId,
            Vector3 position,
            Vector3 projectileDirection,
            int layerMask,
            ISet<EntityId> processedShieldIds,
            out ShieldPranaBase shield)
        {
            shield = null;

            foreach (Collider collider in Physics.OverlapSphere(
                position,
                k_ContainingShieldSearchRadius,
                layerMask,
                QueryTriggerInteraction.Collide))
            {
                ShieldPranaBase candidate = collider.GetComponentInParent<ShieldPranaBase>();

                if (candidate == null || !candidate.BlocksFromAllDirections ||
                    candidate.OwnerPlayerId != targetPlayerId ||
                    IsOwnerOrAllyPlayer(candidate.OwnerPlayerId) ||
                    !candidate.CanBlockProjectile(projectileDirection, 0.0f) ||
                    processedShieldIds.Contains(candidate.GetEntityId()) ||
                    (collider.ClosestPoint(position) - position).sqrMagnitude > Mathf.Epsilon)
                {
                    continue;
                }

                shield = candidate;
                return true;
            }

            return false;
        }

        /// <summary>
        /// 指定されたプレイヤーがこのプラーナの
        /// 所有者または味方チームに属するか判定します。
        /// </summary>
        /// <param name="targetPlayerId">
        /// 判定対象のプレイヤーIDです。
        /// </param>
        /// <returns>
        /// 所有者自身または味方の場合は<c>true</c>です。
        /// </returns>
        protected bool IsOwnerOrAllyPlayer(
            int targetPlayerId)
        {
            int ownerPlayerId =
                OwnerPlayerId;

            if (ownerPlayerId < 0 ||
                targetPlayerId < 0)
            {
                return false;
            }

            if (ownerPlayerId ==
                targetPlayerId)
            {
                return true;
            }

            UnitManager unitManager =
                UnitManager.Instance;

            if (unitManager == null)
            {
                return false;
            }

            int ownerTeamId =
                ResolveTeamId(
                    unitManager,
                    ownerPlayerId);

            int targetTeamId =
                ResolveTeamId(
                    unitManager,
                    targetPlayerId);

            return ownerTeamId >= 0 &&
                targetTeamId >= 0 &&
                ownerTeamId ==
                targetTeamId;
        }

        /// <summary>
        /// UnitManagerまたは登録済みUnitから
        /// 指定プレイヤーのチームIDを取得します。
        /// </summary>
        private static int ResolveTeamId(
            UnitManager unitManager,
            int playerId)
        {
            if (unitManager == null ||
                playerId < 0)
            {
                return -1;
            }

            int teamId =
                unitManager.GetTeamId(
                    playerId);

            if (teamId >= 0)
            {
                return teamId;
            }

            if (!unitManager.TryGetUnit(
                    playerId,
                    out UnitBehavior unitBehavior) ||
                unitBehavior == null)
            {
                return -1;
            }

            return unitBehavior.GetTeamId();
        }

        /// <summary>
        /// 移行期間中の互換性を維持するため、
        /// このプラーナを生成したプレイヤーのIDを返します。
        /// </summary>
        /// <returns>
        /// このプラーナを生成したプレイヤーのIDです。
        /// </returns>
        [Obsolete(
            "PlayerId()は非推奨です。OwnerPlayerIdプロパティを使用してください。")]
        public int PlayerId()
        {
            return OwnerPlayerId;
        }

        /// <summary>
        /// 指定された方向を正規化します。
        /// </summary>
        /// <param name="direction">
        /// 正規化する方向です。
        /// </param>
        /// <returns>
        /// 正規化済みの方向です。
        /// 指定された方向が0の場合はTransformの前方を使用します。
        /// </returns>
        private Vector3 NormalizeDirection(
            Vector3 direction)
        {
            if (direction.sqrMagnitude >
                Mathf.Epsilon)
            {
                return direction.normalized;
            }

            Vector3 transformForward =
                transform.forward;

            if (transformForward.sqrMagnitude >
                Mathf.Epsilon)
            {
                return transformForward.normalized;
            }

            return Vector3.forward;
        }
    }
}
