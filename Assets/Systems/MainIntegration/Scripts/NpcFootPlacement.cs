using UnityEngine;

namespace StoryTell.MainIntegration {
    [RequireComponent(typeof(Animator)), DefaultExecutionOrder(450)]
    public sealed class NpcFootPlacement : MonoBehaviour {
        [SerializeField] private Transform actor;
        [SerializeField] private float soleOffset = .1f;
        [SerializeField] private SkinnedMeshRenderer soleMesh;
        [SerializeField] private Terrain ground;
        [SerializeField, Min(0)] private float clearance = .015f;

        [Header("Foot Plant")]
        [Tooltip("Height above the planted position over which IK fades out (swing phase).")]
        [SerializeField, Min(0.01f)] private float blendHeight = .12f;
        [Tooltip("Corrects for rigs whose foot goal axes differ. Tweak if the foot looks twisted.")]
        [SerializeField] private Vector3 footRotationOffset = Vector3.zero;
        [SerializeField] private bool drawDebug;

        private const float VisibleClearance = .035f;
        private Animator animator;
        private Transform left, right;
        private float leftBottom, rightBottom, settle;
        private int warmup;
        private float nextCalibration;
        private bool calibrated;

        public bool Calibrated => calibrated;
        public float LeftSoleOffset => leftBottom;
        public float RightSoleOffset => rightBottom;
        private float EffectiveClearance => Mathf.Max(clearance, VisibleClearance);

        private void Awake() {
            animator = GetComponent<Animator>();
        }

        private float Height(Vector3 p) =>
            ground ? ground.SampleHeight(p) + ground.transform.position.y : actor.position.y;

        private Vector3 SurfaceNormal(Vector3 worldPos) {
            if (!ground) return Vector3.up;
            Vector3 local = ground.transform.InverseTransformPoint(worldPos);
            var size = ground.terrainData.size;
            return ground.terrainData.GetInterpolatedNormal(local.x / size.x, local.z / size.z);
        }

        private void LateUpdate() {
            if (!actor || !soleMesh || !animator.isInitialized || !animator.isHuman) return;
            if (!left || !right) {
                left = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                right = animator.GetBoneTransform(HumanBodyBones.RightFoot);
            }

            if (!left || !right) return;
            if (!calibrated && ++warmup >= 2 && Time.time >= nextCalibration) {
                nextCalibration = Time.time + .25f;
                Calibrate();
            }

            if (!calibrated || Mathf.Abs(settle) < .0005f) return;
            float step = settle > 0 ? settle : Mathf.Max(settle, -.8f * Time.deltaTime);
            actor.position += Vector3.up * step;
            settle -= step;
        }

        private void Calibrate() {
            // Baking with scale avoids applying the imported 100x FBX scale twice.
            var mesh = new Mesh();
            soleMesh.BakeMesh(mesh, true);
            var vertices = mesh.vertices;
            float minLeft = float.PositiveInfinity,
                minRight = float.PositiveInfinity,
                correction = float.NegativeInfinity;
            foreach (var v in vertices) {
                Vector3 p = soleMesh.transform.position + soleMesh.transform.rotation * v;
                float dl = new Vector2(p.x - left.position.x, p.z - left.position.z).sqrMagnitude;
                float dr = new Vector2(p.x - right.position.x, p.z - right.position.z).sqrMagnitude;
                if (dl < dr) minLeft = Mathf.Min(minLeft, p.y);
                else minRight = Mathf.Min(minRight, p.y);
                correction = Mathf.Max(correction, Height(p) + EffectiveClearance - p.y);
            }

            Destroy(mesh);
            if ((float.IsInfinity(minLeft) && float.IsInfinity(minRight)) || Mathf.Abs(correction) > 1) return;
            // Some imported boot meshes cover one side only; the matching boot shares its sole thickness.
            float known = !float.IsInfinity(minLeft) ? left.position.y - minLeft : right.position.y - minRight;
            leftBottom = Mathf.Clamp(float.IsInfinity(minLeft) ? known : left.position.y - minLeft, .01f, .5f);
            rightBottom = Mathf.Clamp(float.IsInfinity(minRight) ? known : right.position.y - minRight, .01f, .5f);
            settle = correction;
            calibrated = true;
        }

        private void OnAnimatorIK(int layer) {
            if (!calibrated || !ground) return;
            Place(AvatarIKGoal.LeftFoot, leftBottom);
            Place(AvatarIKGoal.RightFoot, rightBottom);
        }

        private void Place(AvatarIKGoal goal, float bottom) {
            // Animated goal pose (before our IK is applied)
            Vector3 animPos = animator.GetIKPosition(goal);
            Quaternion animRot = animator.GetIKRotation(goal);

            Vector3 n = SurfaceNormal(animPos);
            float groundY = Height(animPos);

            // Ankle height for a flat sole resting on the surface.
            // On slopes the vertical gap above the terrain grows by 1/n.y.
            float soleToAnkle = bottom + EffectiveClearance;
            float plantedY = groundY + soleToAnkle / Mathf.Max(n.y, .7f);

            // 1 when the animated foot is at/below the planted height, fading to 0 as it lifts.
            float lift = animPos.y - plantedY;
            float weight = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(lift / blendHeight));

            // Position: only pull toward planted height by `weight`
            Vector3 target = animPos;
            target.y = Mathf.Lerp(animPos.y, plantedY, weight);

            // Rotation: sole flat on the surface, keeping only the animated yaw
            Vector3 fwd = Vector3.ProjectOnPlane(animRot * Vector3.forward, n);
            if (fwd.sqrMagnitude < .001f) fwd = Vector3.ProjectOnPlane(actor.forward, n);
            Quaternion flat = Quaternion.LookRotation(fwd.normalized, n) * Quaternion.Euler(footRotationOffset);
            Quaternion targetRot = Quaternion.Slerp(animRot, flat, weight);

            animator.SetIKPositionWeight(goal, 1f);
            animator.SetIKRotationWeight(goal, 1f);
            animator.SetIKPosition(goal, target);
            animator.SetIKRotation(goal, targetRot);

            if (drawDebug) {
                Debug.DrawLine(animPos, target, Color.red);
                Debug.DrawRay(target, Vector3.down * bottom, Color.green);
                Debug.DrawRay(target, targetRot * Vector3.forward * .2f, Color.blue);
                Debug.DrawRay(target, n * .2f, Color.yellow);
            }
        }
    }
}