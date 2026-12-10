using System;
using UnityEditor;
using UnityEngine;

namespace PranaTactics.Editor.Buildings
{
    /// <summary>
    /// 建物定義を編集してPrefabを再生成するウィンドウです。
    /// </summary>
    public sealed class UrbanBuildingGeneratorWindow : EditorWindow
    {
        /// <summary>
        /// 編集対象の建物定義です。
        /// </summary>
        [SerializeField] private UrbanBuildingDefinition _definition;

        /// <summary>
        /// 最後の生成結果または失敗理由です。
        /// </summary>
        [SerializeField] private string _message;

        /// <summary>
        /// 設定領域のスクロール位置です。
        /// </summary>
        private Vector2 _scroll;

        /// <summary>
        /// 生成ウィンドウを開きます。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Buildings/Generator")]
        private static void Open()
        {
            GetWindow<UrbanBuildingGeneratorWindow>("建物ジェネレーター");
        }

        /// <summary>
        /// 生成条件と実行ボタンを描画します。
        /// </summary>
        private void OnGUI()
        {
            EditorGUILayout.HelpBox("屋上移動用の建物。内部通路は生成しません。カーポートは車1台用です。\n" +
                "試作の縮尺基準: ね列19〜20行の高さ1。既存マップと実Unitは変更しません。", MessageType.Info);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlaying))
            {
                if (GUILayout.Button("既存盤面から採寸して4種類の試作を生成"))
                {
                    Execute(() => UrbanBuildingPrototypeSet.Generate());
                }
                _definition = EditorGUILayout.ObjectField("建物定義", _definition, typeof(UrbanBuildingDefinition), false) as UrbanBuildingDefinition;
                if (_definition != null)
                {
                    _scroll = EditorGUILayout.BeginScrollView(_scroll);
                    var serialized = new SerializedObject(_definition);
                    serialized.Update();
                    SerializedProperty property = serialized.GetIterator();
                    bool enter = true;
                    while (property.NextVisible(enter))
                    {
                        enter = false;
                        if (property.name != "m_Script")
                        {
                            EditorGUILayout.PropertyField(property, true);
                        }
                    }
                    serialized.ApplyModifiedProperties();
                    EditorGUILayout.EndScrollView();
                    if (GUILayout.Button("この定義からPrefabを再生成"))
                    {
                        Execute(() => Selection.activeObject = UrbanBuildingGenerator.Generate(_definition));
                    }
                }
            }
            if (!string.IsNullOrEmpty(_message))
            {
                EditorGUILayout.HelpBox(_message, MessageType.None);
            }
        }

        /// <summary>
        /// 生成結果を表示し、失敗理由を保持します。
        /// </summary>
        private void Execute(Action action)
        {
            try
            {
                action();
                _message = "生成完了: Assets/Art/Buildings/Generated";
            }
            catch (Exception exception)
            {
                _message = exception.Message;
                Debug.LogException(exception);
            }
        }
    }
}
