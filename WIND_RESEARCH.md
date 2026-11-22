# 시나리오 바람 조사

## 1549 — 사고 보고서, FDR, 주변 항공기

- NTSB 최종보고서 §1.7은 센트럴파크 지상풍을 14:51 EST 290°/8kt, 15:51 EST 310°/9kt로 기록한다. 당시 LGA ATIS는 340°/13kt였다. §1.16.3은 시뮬레이터에 바람을 입력했다고 기록한다. 본문에는 고도별 풍향·풍속 표가 없다. 도킷 2DD의 공항 복귀 시험 입력은 340° 진방위/13kt이며, 정상 착륙 비교 시험 입력은 360°/8kt였다. 둘 다 시험 입력이다. [NTSB 최종보고서 §1.7·1.16.3 및 부록 B ATIS](https://www.ntsb.gov/investigations/AccidentReports/Reports/AAR1003.pdf) · [도킷 2DD, pp. 2–3](https://data.ntsb.gov/Docket/Document/docBLOB?FileExtension=.PDF&FileName=Simulator-Results.pdf&ID=40314093)
- 도킷 5A §4에는 다른 항공기 두 대가 보고한 LGA 접근 상층풍이 있다. 예를 들어 15:37 EST 기압고도 3,710ft에서 321°/18kt, 15:43에 2,000ft에서 327°/17kt, 15:48에 2,260ft에서 323°/14kt였다. 부근 지상 관측도 센트럴파크와 LGA 이외 지점까지 포함한다. [NTSB 기상 사실보고서, pp. 3–6](https://data.ntsb.gov/Docket/Document/docBLOB?FileExtension=.PDF&FileName=Meteorology.pdf&ID=40312568)
- 도킷 10A의 표 1과 도표 9에 사고기 풍향·풍속 채널이 있다. 10B 원본 CSV에서 시나리오 앵커 15:27:10.4 EST 전후를 읽으면, 15:27:07.108에 12kt, 07.608에 진북 기준 322°, 11.108에 14kt, 11.608에 324°가 기록됐다. 풍향과 풍속의 기록 시각은 0.5초 다르다. 근접 시각 15:27:10.264의 FDR 전파고도 채널 2는 2,770ft다. [FDR 사실보고서, pp. 10-7·10-18](https://data.ntsb.gov/Docket/Document/docBLOB?FileExtension=.PDF&FileName=FDR-Factual-Report.pdf&ID=40312608) · [FDR 원본 CSV ZIP](https://data.ntsb.gov/Docket/Document/docBLOB?FileExtension=zip&FileName=Flight+Data+Recorder+10B+-+Attachment+1+-+Tabular+Data-Master&ID=40311997)
- 도킷 13의 성능 연구는 사고기 바람을 시간별로 비교하고 고도별 평활 곡선까지 제시한다. 분석에서 평활 곡선을 사용할 때 수직풍은 0으로 가정했다. 1549 재현용 수평풍 후보는 이 곡선과 FDR이며, 수직풍이나 바람 시어 발생을 입증하는 자료는 확인되지 않았다. 이전 조사에서 말한 ‘상층풍 수치 없음’은 최종보고서 본문의 범위로 한정된다. [NTSB 성능 연구, pp. 12–13·43–44, 그림 12–13](https://data.ntsb.gov/Docket/Document/docBLOB?FileExtension=.PDF&FileName=Aircraft-Performance.pdf&ID=40322563)

## 김리 — 사고 보고서, 지상 관측, 위니펙 상층 관측

- 캐나다 조사위원회 Lockwood 최종보고서와 사고 경과를 확인했다. 해당 보고서에서 김리 착륙 시 풍향·풍속, 사고 항적의 고도별 바람, 35,000ft 엔진 정지 지점의 풍향·풍속은 확인되지 않았다. [캐나다 조사위원회 최종보고서, Part II](https://www.faa.gov/sites/faa.gov/files/2024-12/AirCanada143_C-GAUN.pdf)
- 1983-07-23 캐나다 환경기후변화부(ECCC) 시간별 지상 관측이 있다. CSV는 현지 표준시(CST)를 쓰므로 시나리오의 일광절약시간(CDT)으로는 한 시간을 더한다. 풍향은 원본의 10° 단위 값을 환산했다. [김리 ECCC CSV, 관측소 3736](https://climate.weather.gc.ca/climate_data/bulk_data_e.html?format=csv&stationID=3736&Year=1983&Month=7&Day=23&timeframe=1&submit=Download+Data) · [위니펙 ECCC CSV, 관측소 3698](https://climate.weather.gc.ca/climate_data/bulk_data_e.html?format=csv&stationID=3698&Year=1983&Month=7&Day=23&timeframe=1&submit=Download+Data) · [ECCC 시간·단위 사양](https://climate.weather.gc.ca/doc/Technical_Documentation.pdf)

| 관측소 | 19:00 CST / 20:00 CDT | 20:00 CST / 21:00 CDT |
|---|---:|---:|
| 김리 5031038 | 350° / 9km/h | 340° / 4km/h |
| 위니펙 공항 5023222 | 350° / 7km/h | 360° / 9km/h |

NOAA IGRA의 위니펙 공항 관측소 CAM00071852에서 1983-07-24 00 UTC(7월 23일 19:00 CDT) 고도별 바람을 확인했다. 비행 약 1시간 전의 주변 관측이며, 이 시간의 관측에 3,600m보다 높은 층은 없다. 35,000ft 엔진 정지 위치부터 김리까지의 바람장과 수직풍은 여전히 미확인이다. [위니펙 IGRA 관측 원본 ZIP](https://www.ncei.noaa.gov/pub/data/igra/data/data-por/CAM00071852-data.txt.zip) · [NOAA IGRA 사양](https://www.ncei.noaa.gov/products/weather-balloon/integrated-global-radiosonde-archive)

| 위니펙 관측 고도 m | 600 | 900 | 1,200 | 1,800 | 2,100 | 2,400 | 2,700 | 3,600 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| 풍향 ° | 320 | 320 | 340 | 325 | 325 | 15 | 5 | 5 |
| 풍속 m/s | 4.6 | 4.1 | 7.7 | 6.7 | 4.6 | 5.1 | 6.1 | 7.2 |

## 바람 도입 시 바뀌는 계산

현재 `WeatherData.windMps`는 두 시나리오에서 0으로 초기화한다. `ScenarioRunner.ResetToStart`가 물리에 전달하는 날씨 값은 `turbulenceMps`다. 공력은 난류 표본만 국소 월드 속도에서 뺀다.

| 영역 | 현재 구현과 바람 도입 시 필요한 변경 |
|---|---|
| 공력 | `DitchingAircraft.ApplyAerodynamics`에서 패널의 `Rb.GetPointVelocity`로 공력을 계산한다. 평균풍과 돌풍을 함께 빼고 나서 동압·받음각·옆미끄럼각을 계산한다. 초기 상태가 TAS로 주어졌으면 월드 초기 속도에 바람을 더한다. 고도별 풍향은 진북 기준 ‘불어오는 방향’에서 Unity X=동, Z=북의 속도 벡터로 변환한다. |
| Dubins 경로 | `DubinsPath.TurnRadius`의 `V²/(g·tan φ)`는 공기 기준 반경이다. 일정한 풍속에서도 선회 중 누적된 표류만큼 지상 궤적이 이동한다. 선회에는 공기 기준 반경과 통과 시간을 사용하고, 지상 경유점과 종단 지상항적을 만족하도록 경로를 다시 푼다. 고도나 시간에 따라 바람이 변하면 구간별 적분이 필요하다. |
| 도달성 판정 | `DubinsReachability`는 무풍의 거리/L/D로 고도를 소모하고 `GlideRing`은 원을 그린다. 공기 기준 TAS로 에너지 여유를 계산하면서 지상 이동과 구간 소모는 바람에 따른 통과 시간으로 적분한다. 순풍·역풍의 비대칭 도달 영역과, 횡풍이 커 전진 또는 목표 항적 유지가 불가능한 경우를 HUD와 같은 결과로 처리한다. 수로의 접수 전 잉여 에너지 소진 예산도 남은 지상 길이와 소요 시간으로 재계산한다. |
| FAF 기준 | 활주로 진입단, 이설 오프셋, 최종 접근축과 공시 FAF 좌표는 지상 기하로 관리한다. 현 모델의 `fafDistanceM / bestLD` 요구고도는 해당 지상 구간을 실제로 통과하는 동안의 고도 손실로 바꾼다. 고정 경사 목표와 도달에 필요한 최소 에너지를 따로 측정하고, 크랩각과 속도·고도 허용 범위를 검증한다. |
| 황금값 | 정적 익형, 공기 기준 극선, 기존 착수 물리의 무풍 회귀는 보존한다. T22·T25·T41/L/M의 Dubins·지연·완주·수로 항목, T46·T49·T50의 경로 결과와 T53·T55·T56의 정렬/완주 결과에는 별도의 풍속 사례가 필요하다. 바람 데이터를 적용하기 전에 0 벡터가 기존 결과를 재현해야 한다. |
| 자동조종 추종 | `GlideAutopilot`의 횡편차와 경로 진행은 지상 기준으로, 뱅크와 공력 제한은 공기 기준으로 유지한다. 경로 접선은 원하는 항적이고 기체 방위에는 크랩 보정을 적용한다. 고정 경로 예측과 실제 추종이 같은 풍장·기준 속도를 사용해야 경로 재확정 임계가 의미를 갖는다. |
| 플레어와 접지 | `Flare`는 목표 피치·수평 날개를 제어한다. `ScenarioVerification`과 `RiverCapacityVerification`은 최저점 고도로 플레어를 시작한다. TAS·AoA가 양력과 실속 여유를, 지상 수직속도가 접지 강하율을, 지상 전진속도가 남은 거리와 감속 시간을 결정한다. 수면 슬래밍에는 수면 상대속도가 필요하며, 대기 바람을 수면 속도로 사용하지 않는다. |

직선 목표 항적의 단위벡터를 `t`, 수평 바람을 `w`로 두면, 해당 항적을 유지하는 대지속도는 `w·t + sqrt(TAS_horizontal² − |w_perp|²)`다. 제곱근의 실수 해가 없거나 대지속도가 양수가 아니면 그 방향으로 필요한 전진을 할 수 없다. 활공 손실은 같은 거리에서 순풍과 역풍이 다르게 만든 통과 시간을 반영한다.

## 대기속도와 대지속도를 구분해야 하는 코드

| 위치 | 현재 값과 필요한 의미 |
|---|---|
| `DitchingAircraft.Airspeed`, `DitchingHud.OnGUI` | `Rb.linearVelocity.magnitude`를 대기속도로 표시한다. HUD의 최적 활공속도 편차와 `ScenarioFlightAlerts`의 CAS 근사는 TAS를 읽어야 한다. `SinkRate`와 HUD 수직속도는 월드 수직속도 그대로다. |
| `DitchingAircraft.ApplyAerodynamics`, `ScenarioVerification`의 기체축 속도 진단 | 월드 강체 속도를 국소 기류와 구분한다. 전자는 돌풍만 빼며 후자는 `InverseTransformDirection(linearVelocity)`를 읽는다. 받음각·옆미끄럼각을 계산하는 자리는 평균풍을 뺀 공기속도가 필요하다. |
| `ScenarioDefinition.StartVelocityWorld`, `ScenarioRunner.ResetToStart`, `DitchSimHarness.Create`, `SceneBootstrap.ResetToStart` | 방위와 `startAirspeedMps`로 만든 벡터가 강체 초기속도에 직접 들어간다. 대기 기준 초기 상태와 월드 강체 초기속도를 호출부에서 구분해야 한다. |
| `DubinsMarginTracker.Recompute`, `DubinsVerification`의 지연·경로 검증, `ScenarioVerification`, `GlideRing.BestGlideReachEnergy` | `Airspeed` 또는 초기 대기속도로 에너지를 계산한다. 실시간 트래커와 지연 검증은 한편 `linearVelocity.x/z`로 지상 항적을 구한다. 그 항적을 공기 기준 Dubins의 초기 기수로 넘기는 계약을 분리해야 한다. |
| `GlideAutopilot.SteerAlongDubins`, `SteerFinal` | 반경과 뱅크에 쓰는 `Airspeed`는 TAS다. 최종 접근의 정착시간→지상 전방 거리 환산에는 지상 전진속도가 필요하다. 현재 기체 방위와 지상 경로 접선의 직접 비교는 크랩각을 반영해야 한다. |
| `DitchingAircraft.UpdateGlideRatio`, `ScenarioDefinition.ApproachTimeLimitSec`, `RunFlare`·`ScenarioVerification` | 현재/3초 활공비는 지상 수평 이동과 고도 손실의 비이며 공력 L/D와 구분해야 한다. 비행 시간 예산은 지상 거리와 지상 속도, 플레어 중 최저 속도는 실속 진단이라면 TAS가 필요하다. |
| `DitchingAircraft.ImpactAirspeed`, `PostStep`, `MechanicalEnergy`, `ApplyWaterForces` | 현재 충격 속도 라벨은 월드 속도 크기다. 공기 기준 접지 TAS와 지면·수면 기준 충격 속도를 각각 기록한다. 정지 판정, 강체 에너지 장부와 슬래밍에는 월드 속도나 수면 상대속도를 사용한다. |

## WINDSHEAR 설계안

1. 반응형 경고로 시작한다. 검증된 평균 풍장과 별도 난류 표본을 구분하고, 고정 물리 시간축에서 실제로 통과한 위치의 바람 벡터를 기록한다. 최소 두 유효 표본이 확보된 뒤 풍속 변화를 계산한다. 표본 시간 간격과 공간적으로 불연속인 데이터의 경계를 기록한다.
2. NASA의 F-factor 형태를 평가한다. `F = dot(dW/dt, 공기속도 단위벡터)/g − 수직풍(위가 양수)/TAS`. 벡터를 미분한 뒤 투영하면 일정한 바람에서 단순 선회로 기수가 변하는 효과를 거를 수 있다. 국소 역풍 감소, 순풍 증가, 하강기류 진입이 불리한 사건이다. TAS 감소와 지상 강하율은 사건 설명과 검증에 함께 기록한다. [NASA F-factor 정의](https://ntrs.nasa.gov/api/citations/19930010404/downloads/19930010404.pdf?attachment=true) · [NASA 평균 노출시간 연구](https://ntrs.nasa.gov/citations/19940022090)
3. 전파고도·접근 단계·충분한 데이터가 경고를 무장시키고, 기체별 에너지 손실 한계와 지속 조건이 충족되면 WINDSHEAR를 발동시킨다. 종료에는 별도 회복 조건을 둔다. 수치 문턱과 필터/지속 시간은 무추력 모델에 적용할 근거를 확보한 뒤 결정한다. FAA 기준도 가용 성능과 난류 오경보를 함께 고려한다. 경고 상태는 남기고 음성 우선순위는 STALL 아래, EGPWS PULL UP 위로 제안한다. [FAA AC 25-12](https://www.faa.gov/documentLibrary/media/Advisory_Circular/AC_25-12.pdf) · [Honeywell 경고 우선순위, pp. 38–39](https://skybrary.aero/sites/default/files/bookshelf/3364.pdf)
4. 무풍·균일 수평풍·같은 풍장에서의 선회·단순 조종 강하·통상 난류는 음성 미발동, 검증된 역풍 손실·하강기류는 발동으로 시험한다. 같은 풍장에서 물리 스텝을 바꿔도 경보 시각이 일치하는지, 복수 경고의 선택과 해제, 시나리오 리셋을 함께 검증한다.
