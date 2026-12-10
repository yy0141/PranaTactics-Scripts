using UnityEngine;

namespace PranaTactics.Editor.Validation
{
    internal interface IRangedAttackPreview
    {
        float Duration { get; }
        void SetHand(bool isMain);
        bool ShowsArm(float seconds);
        string GetStage(float seconds);
        void Render(float seconds, Vector3 target, Camera camera);
    }
}
