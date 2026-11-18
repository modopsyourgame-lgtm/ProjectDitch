using UnityEngine;

namespace Ditching.Scenario
{
    /// <summary>
    /// 기체를 따라가는 추격 카메라. 거리·각도·시야를 인스펙터에 노출한다.
    /// 기본값은 지형 폴리곤과 활공 도달원이 함께 보이도록 뒤로 멀리, 위에서 내려다보게 잡았다.
    /// </summary>
    public class ChaseCamera : MonoBehaviour
    {
        public Transform target;
        public DitchingAircraft aircraft;

        [Header("배치")]
        [Tooltip("기체 뒤쪽 거리 [m].")]
        public float distance = 320f;
        [Tooltip("기체 위쪽 높이 [m].")]
        public float height = 160f;
        [Tooltip("카메라가 바라보는 지점을 기체보다 얼마나 앞에 둘지 [m]. 진행 방향이 넓게 보인다.")]
        public float lookAheadM = 400f;

        [Header("추종")]
        [Tooltip("위치 추종 계수 (0~1). 클수록 즉시 따라간다.")]
        public float positionLerp = 0.10f;
        public float rotationLerp = 0.14f;
        [Tooltip("true 면 기수 방향을 따라 돌고, false 면 방위를 고정한다.")]
        public bool followHeading = true;

        [Tooltip("기체 롤을 카메라가 따라가는 비율. 0 = 항상 월드 수평(화면 수평선이 절대 기울지 않는다), " +
                 "1 = 기체와 완전히 같이 롤. " +
                 "0 이면 뱅크가 화면에 전혀 나타나지 않아 조종사가 기울어진 것을 알 수 없다 " +
                 "(이 값이 0 이었던 것이 '몇 초 만에 뒤집힌다' 는 문제의 직접 원인이었다).")]
        [Range(0f, 1f)] public float rollFollow = 0.5f;

        [Header("시야")]
        public float fieldOfView = 55f;
        public float nearClip = 1f;
        public float farClip = 80000f;

        Camera cam;

        void Awake()
        {
            cam = GetComponent<Camera>();
            if (cam == null) cam = gameObject.AddComponent<Camera>();
        }

        void LateUpdate()
        {
            if (target == null) return;

            cam.fieldOfView = fieldOfView;
            cam.nearClipPlane = nearClip;
            cam.farClipPlane = farClip;

            Vector3 focus = aircraft != null ? aircraft.Rb.worldCenterOfMass : target.position;

            // 기수 방향을 수평면에 투영해 쓴다. 기체가 뒤집혀도 카메라가 뒤집히지 않는다.
            Vector3 fwd = followHeading ? target.forward : Vector3.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();

            Vector3 want = focus - fwd * distance + Vector3.up * height;
            transform.position = Vector3.Lerp(transform.position, want, positionLerp);

            Vector3 lookAt = focus + fwd * lookAheadM;

            // 카메라 '위' 벡터를 월드 수평과 기체 up 사이에서 섞는다.
            // rollFollow = 0 이면 예전 동작(항상 월드 수평)과 완전히 같다.
            Vector3 up = CameraUp(fwd);
            Quaternion wantRot = Quaternion.LookRotation(lookAt - transform.position, up);
            transform.rotation = Quaternion.Slerp(transform.rotation, wantRot, rotationLerp);
        }

        /// <summary>
        /// 카메라 up 벡터. 기체 롤 각도의 rollFollow 배만큼 시선축 둘레로 월드 up 을 돌린다.
        ///
        /// 기체 up 을 직접 Slerp 하지 않는 이유 : 기체가 피치까지 먹은 상태에서는
        /// 두 벡터의 보간이 롤이 아닌 성분을 섞어 화면이 미끄러진다.
        /// 시선축 둘레 회전으로 두면 화면 기울기가 정확히 rollFollow x 뱅크각이 된다.
        /// </summary>
        Vector3 CameraUp(Vector3 horizontalForward)
        {
            if (rollFollow <= 0.0001f || aircraft == null) return Vector3.up;
            float roll = aircraft.RollDeg() * Mathf.Clamp01(rollFollow);
            return Quaternion.AngleAxis(roll, horizontalForward) * Vector3.up;
        }

        public void SnapToTarget()
        {
            if (target == null) return;
            Vector3 focus = aircraft != null ? aircraft.Rb.worldCenterOfMass : target.position;
            Vector3 fwd = target.forward; fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();
            transform.position = focus - fwd * distance + Vector3.up * height;
            transform.rotation = Quaternion.LookRotation(focus + fwd * lookAheadM - transform.position, CameraUp(fwd));
        }
    }
}
