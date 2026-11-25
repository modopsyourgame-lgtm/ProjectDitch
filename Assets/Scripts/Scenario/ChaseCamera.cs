using UnityEngine;
using UnityEngine.InputSystem;

namespace Ditching.Scenario
{
    /// <summary>
    /// 기체를 따라가는 추격 카메라. 거리·각도·시야를 인스펙터에 노출한다.
    /// 기본 시야에서 양쪽 날개와 기수 자세가 읽히도록 잡는다.
    /// </summary>
    public class ChaseCamera : MonoBehaviour
    {
        public Transform target;
        public DitchingAircraft aircraft;

        [Header("배치")]
        [Tooltip("기체 뒤쪽 거리 [m].")]
        public float distance = 84f;
        [Tooltip("기체 위쪽 높이 [m].")]
        public float height = 33f;
        [Tooltip("카메라가 바라보는 지점을 기체보다 얼마나 앞에 둘지 [m]. 진행 방향이 넓게 보인다.")]
        public float lookAheadM = 12f;

        [Header("추종")]
        [Tooltip("위치 추종 계수 (0~1). 클수록 즉시 따라간다.")]
        public float positionLerp = 0.10f;
        public float rotationLerp = 0.14f;
        [Tooltip("true 면 기수 방향을 따라 돌고, false 면 방위를 고정한다.")]
        public bool followHeading = true;

        [Tooltip("카메라가 기체와 같은 방향으로 롤하는 비율. 0 = 월드 수평, 1 = 뱅크 전체를 따라간다.")]
        [Range(0f, 1f)] public float rollFollow = 0.5f;

        [Header("시야")]
        public float fieldOfView = 55f;
        public float nearClip = 1f;
        public float farClip = 80000f;

        Camera cam;
        Vector3 offset;
        float zoom = 1f;

        void Awake()
        {
            cam = GetComponent<Camera>();
            if (cam == null) cam = gameObject.AddComponent<Camera>();
        }

        void LateUpdate()
        {
            if (target == null) return;

            float scroll = Mouse.current?.scroll.ReadValue().y ?? 0f;
            if (InputSystem.settings.scrollDeltaBehavior == InputSettings.ScrollDeltaBehavior.KeepPlatformSpecificInputRange &&
                Application.platform is RuntimePlatform.WindowsEditor or RuntimePlatform.WindowsPlayer)
                scroll /= 120f;
            zoom = Mathf.Clamp(zoom * Mathf.Exp(-0.18f * Mathf.Clamp(scroll, -4f, 4f)), 0.58f, 3.5f);
            PlaceCamera(false);
        }

        public void SnapToTarget() => PlaceCamera(true);

        void PlaceCamera(bool snap)
        {
            if (target == null) return;
            cam.fieldOfView = fieldOfView;
            cam.nearClipPlane = nearClip;
            cam.farClipPlane = farClip;

            Vector3 focus = aircraft != null ? aircraft.Rb.worldCenterOfMass : target.position;
            Vector3 fwd = followHeading ? target.forward : Vector3.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();

            // 기체의 월드 이동은 즉시 따르고, 기체 기준 카메라 오프셋만 보간한다.
            Vector3 desiredOffset = (-fwd * distance + Vector3.up * height) * zoom;
            offset = snap ? desiredOffset : Vector3.Slerp(offset, desiredOffset, positionLerp);
            transform.position = focus + offset;

            Vector3 sight = fwd * (lookAheadM * zoom) - offset;
            Quaternion level = Quaternion.LookRotation(sight, Vector3.up);
            // RollDeg의 +는 오른쪽 날개가 내려가는 뱅크다. Unity의 +Z 회전은 오른쪽을 올린다.
            float roll = aircraft != null ? -aircraft.RollDeg() * rollFollow : 0f;
            Quaternion desiredRotation = level * Quaternion.AngleAxis(roll, Vector3.forward);
            transform.rotation = snap ? desiredRotation : Quaternion.Slerp(transform.rotation, desiredRotation, rotationLerp);
        }
    }
}
