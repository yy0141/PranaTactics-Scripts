using UnityEngine;

namespace PranaTactics.Rendering
{
    /// <summary>
    /// ゲームプレイ用カメラの背景と視点移行中の背景補間を管理します。
    /// </summary>
    /// <remarks>
    /// カメラ専用のSkyboxを使用し、環境光や他のカメラの背景を変更しません。
    /// </remarks>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public sealed class GameplayCameraBackground : MonoBehaviour
    {
        /// <summary>
        /// 戦術背景の混合率を指定するShaderプロパティです。
        /// </summary>
        private static readonly int s_tacticalBlendId = Shader.PropertyToID("_TacticalBlend");

        /// <summary>
        /// 背景の描画対象です。
        /// </summary>
        private Camera _camera;

        /// <summary>
        /// カメラ専用の背景コンポーネントです。
        /// </summary>
        private Skybox _skybox;

        /// <summary>
        /// 通常表示に使用する共有マテリアルです。
        /// </summary>
        private Material _viewMaterial;

        /// <summary>
        /// 視点移行時だけ生成する専用マテリアルです。
        /// </summary>
        private Material _transitionMaterial;

        /// <summary>
        /// 指定されたカメラへ視点に対応する背景を設定します。
        /// </summary>
        /// <param name="camera">
        /// ゲーム画面またはスコープを描画するカメラです。
        /// </param>
        /// <param name="isMacroView">
        /// 戦術背景を使用する場合は<c>true</c>です。
        /// </param>
        public static GameplayCameraBackground Configure(Camera camera, bool isMacroView)
        {
            if (camera == null)
            {
                return null;
            }

            string materialPath = isMacroView
                ? "Rendering/Skyboxes/TacticalOverview"
                : "Rendering/Skyboxes/NeighborhoodDaylight";
            Material material = Resources.Load<Material>(materialPath);

            if (material == null)
            {
                Debug.LogError($"背景マテリアルが見つかりません: {materialPath}", camera);
                return null;
            }

            if (!camera.TryGetComponent(out GameplayCameraBackground background))
            {
                background = camera.gameObject.AddComponent<GameplayCameraBackground>();
            }

            background._camera = camera;
            background._viewMaterial = material;

            if (!camera.TryGetComponent(out background._skybox))
            {
                background._skybox = camera.gameObject.AddComponent<Skybox>();
            }

            background.RestoreView();
            return background;
        }

        /// <summary>
        /// 通常表示へ戻し、視点移行用マテリアルを解放します。
        /// </summary>
        public void RestoreView()
        {
            if (_skybox != null && _viewMaterial != null)
            {
                _skybox.material = _viewMaterial;
                _skybox.enabled = true;
                _camera.clearFlags = CameraClearFlags.Skybox;
            }

            ReleaseTransitionMaterial();
        }

        /// <summary>
        /// 昼空から戦術背景への混合率を設定します。
        /// </summary>
        /// <param name="blend">
        /// 0で昼空、1で戦術背景を表示する混合率です。
        /// </param>
        public void SetTacticalBlend(float blend)
        {
            if (_skybox == null || _viewMaterial == null)
            {
                return;
            }

            if (_transitionMaterial == null)
            {
                _transitionMaterial = new Material(_viewMaterial);
                _skybox.material = _transitionMaterial;
            }

            _transitionMaterial.SetFloat(s_tacticalBlendId, Mathf.Clamp01(blend));
        }

        /// <summary>
        /// カメラの破棄時に専用マテリアルを解放します。
        /// </summary>
        private void OnDestroy()
        {
            ReleaseTransitionMaterial();
        }

        /// <summary>
        /// 所有する視点移行用マテリアルを解放します。
        /// </summary>
        private void ReleaseTransitionMaterial()
        {
            if (_transitionMaterial != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(_transitionMaterial);
                }
                else
                {
                    DestroyImmediate(_transitionMaterial);
                }

                _transitionMaterial = null;
            }
        }
    }
}
