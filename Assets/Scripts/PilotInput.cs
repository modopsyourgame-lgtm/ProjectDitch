using UnityEngine;
using UnityEngine.InputSystem;

namespace Ditching
{
    /// <summary>
    /// Pitch = W (기수 하강) / S (기수 상승), Roll = A/D, Yaw = Q/E.
    /// 이 프로젝트는 activeInputHandler=1 (New Input System 전용) 이므로 Keyboard.current 를 쓴다.
    /// </summary>
    public class PilotInput : MonoBehaviour
    {
        public DitchingAircraft aircraft;
        [Tooltip("입력단 추가 지연. 기본 0 = 즉시. 조종면 동역학은 DitchingAircraft 의 " +
                 "편향 속도 한계(elevator/aileron/rudderRateDegPerSec)가 담당하므로 " +
                 "여기서 또 지연을 걸면 이중으로 느려진다.")]
        public float inputRate = 0f;

        float pitch, roll, yaw;

        void Reset() { aircraft = GetComponent<DitchingAircraft>(); }

        void Awake() { if (aircraft == null) aircraft = GetComponent<DitchingAircraft>(); }

        void Update()
        {
            if (aircraft == null) return;

            float tp = 0f, tr = 0f, ty = 0f;
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.wKey.isPressed) tp -= 1f;
                if (kb.sKey.isPressed) tp += 1f;
                if (kb.dKey.isPressed) tr += 1f;
                if (kb.aKey.isPressed) tr -= 1f;
                if (kb.eKey.isPressed) ty += 1f;
                if (kb.qKey.isPressed) ty -= 1f;
            }

            if (inputRate <= 0f)
            {
                pitch = tp; roll = tr; yaw = ty;
            }
            else
            {
                float k = Mathf.Clamp01(Time.deltaTime * inputRate * 4f);
                pitch = Mathf.Lerp(pitch, tp, k);
                roll = Mathf.Lerp(roll, tr, k);
                yaw = Mathf.Lerp(yaw, ty, k);
            }

            aircraft.pitchInput = pitch;
            aircraft.rollInput = roll;
            aircraft.yawInput = yaw;
        }
    }
}
