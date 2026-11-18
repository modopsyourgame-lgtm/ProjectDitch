using System;

namespace Ditching
{
    /// <summary>
    /// 재기준화 재현 전용 입력 오버라이드.
    ///
    /// 옛 황금값(GoldenValues.A320Legacy / A320LedgerOnly, B767Spec.Legacy* / LedgerOnly*, GimliScenario.Legacy* / LedgerOnly*)은
    /// 그 당시의 극선뿐 아니라 그 당시의 파생 상수(FAF 거리, 접수 속도)로 측정된 값이다. 파생 상수를 새 극선으로 재유도한 뒤에도
    /// 옛 황금값을 비트 단위로 재현하려면 극선 모드와 함께 그 당시 입력을 되돌려야 한다. 여기가 그 스위치다.
    /// 정상 동작에서는 전부 null 이며, 시나리오·spec 팩토리는 null 이면 현재 값을 쓴다.
    /// </summary>
    public static class RegressionInputs
    {
        public static float? HudsonFafM;
        public static float? GimliFafM;
        public static float? A320TouchdownMps;
        public static float? B767TouchdownMps;

        /// <summary>[10-a] 이전 / 장부 정리 후 황금값을 측정할 때의 입력 (2026-09-14 ~ 15).</summary>
        public static readonly float HistoricalHudsonFafM = 4630f;
        public static readonly float HistoricalGimliFafM = 4270f;
        public static readonly float HistoricalA320TouchdownMps = 77.4f;
        public static readonly float HistoricalB767TouchdownMps = 62f;

        /// <summary>옛 입력을 잠시 적용하고 되돌리는 스코프. 옛 황금값 재현(T41L/T41M, T44/T46 재현 검사)에만 쓴다.</summary>
        public struct HistoricalScope : IDisposable
        {
            float? h, g, a, b;
            public static HistoricalScope Begin()
            {
                var s = new HistoricalScope { h = HudsonFafM, g = GimliFafM, a = A320TouchdownMps, b = B767TouchdownMps };
                HudsonFafM = HistoricalHudsonFafM; GimliFafM = HistoricalGimliFafM;
                A320TouchdownMps = HistoricalA320TouchdownMps; B767TouchdownMps = HistoricalB767TouchdownMps;
                return s;
            }
            public void Dispose() { HudsonFafM = h; GimliFafM = g; A320TouchdownMps = a; B767TouchdownMps = b; }
        }
    }
}
