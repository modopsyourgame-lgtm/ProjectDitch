using UnityEngine;

namespace Ditching
{
    /// <summary>
    /// 씨앗 기반 순수 해시 난수. UnityEngine.Random 은 전역 상태라 호출 순서에 따라
    /// 값이 달라져 결정론이 깨진다. 여기서는 (seed, index) -> 값 이 항상 같다.
    /// </summary>
    public static class DeterministicNoise
    {
        public static uint Hash(uint x)
        {
            x ^= x >> 16; x *= 0x7feb352du;
            x ^= x >> 15; x *= 0x846ca68bu;
            x ^= x >> 16;
            return x;
        }

        /// <summary>[0, 1)</summary>
        public static float Unit01(int seed, int index)
        {
            uint h = Hash((uint)seed * 0x9E3779B9u ^ Hash((uint)index * 0x85EBCA6Bu));
            return h * (1f / 4294967296f);
        }

        /// <summary>[-1, 1]</summary>
        public static float Unit(int seed, int index) => Unit01(seed, index) * 2f - 1f;
    }

    /// <summary>
    /// 저주파 대기 난류. 시간과 스팬 방향 위치의 함수라 좌우 날개가 서로 다른 기류를 본다.
    /// (공간 상관이 없으면 양 날개에 같은 돌풍이 걸려 좌우 양력차가 생기지 않는다.)
    ///
    /// intensity = 0 이면 Sample() 이 정확히 Vector3.zero 를 반환한다.
    /// 즉 난류를 끈 상태는 이 기능이 없던 때와 비트 단위로 동일하다.
    /// </summary>
    [System.Serializable]
    public class TurbulenceField
    {
        [Tooltip("난류 강도 [m/s]. 0 이면 완전히 꺼진다.")]
        public float intensity = 0f;
        [Tooltip("난류 씨앗. 같은 씨앗이면 항상 같은 기류 이력.")]
        public int seed = 4242;
        [Tooltip("최저 옥타브 주파수 [Hz]. 저주파일수록 긴 파장의 기류 변동.")]
        public float baseFrequencyHz = 0.07f;
        [Tooltip("스팬 방향 상관 파장 [m]. 이 길이만큼 떨어지면 위상이 한 바퀴 돈다.")]
        public float spanWavelength = 70f;

        const int Octaves = 3;
        readonly float[] phase = new float[3 * Octaves];
        int builtSeed = int.MinValue;

        void EnsurePhases()
        {
            if (builtSeed == seed) return;
            builtSeed = seed;
            for (int i = 0; i < phase.Length; i++)
                phase[i] = DeterministicNoise.Unit01(seed, i) * Mathf.PI * 2f;
        }

        /// <param name="spanCoord">기체 로컬 스팬 좌표(= localPos.x). 좌우 비대칭의 원천.</param>
        public Vector3 Sample(float spanCoord, float time)
        {
            if (intensity <= 0f) return Vector3.zero;
            EnsurePhases();
            return new Vector3(Axis(0, time, spanCoord),
                               Axis(1, time, spanCoord),
                               Axis(2, time, spanCoord)) * intensity;
        }

        float Axis(int axis, float t, float s)
        {
            float sum = 0f, norm = 0f;
            float kSpan = 2f * Mathf.PI / Mathf.Max(1e-3f, spanWavelength);
            for (int k = 0; k < Octaves; k++)
            {
                float m = 1 << k;                 // 1, 2, 4
                float amp = 1f / m;
                sum += amp * Mathf.Sin(2f * Mathf.PI * baseFrequencyHz * m * t
                                       + phase[axis * Octaves + k]
                                       + s * kSpan * m);
                norm += amp;
            }
            return sum / norm;
        }
    }
}
