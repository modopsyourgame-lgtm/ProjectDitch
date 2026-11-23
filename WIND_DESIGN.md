# 바람 구현 설계안

## 1. 좌표계, 데이터, 회귀 스위치

- 강체 속도 `Vworld = Rb.linearVelocity`는 지상 기준 3차원 벡터로 유지한다. HUD 대지속도는 `|Vworld.xz|`, 월드 강하율은 `−Vworld.y`다. 공기 기준 속도 `Vair = Vworld − Wmean`, TAS는 `|Vair|`다. 스트립 공력은 각 패널 위치의 강체 점속도에서 그곳의 평균풍과 기존 난류 표본을 뺀다. 수면은 독립 매질이며, 물 고유의 속도가 생기기 전까지 기존 정지 수면을 사용한다.
- `WeatherData.windMps`의 의미는 월드에서 공기가 움직이는 방향과 속도다. 기상 풍향 `θ`가 진북 기준 불어오는 방향이면 Unity(X=동, Z=북)의 수평풍은 `−speed × (sin θ, cos θ)`다. 후보 데이터에는 좌표계·시간대·고도 기준·관측/재구성 구분·지원 범위·자료 버전을 기록한다. 런타임과 예측이 동일한 읽기 전용 표본 함수를 쓴다.
- **사용자 바람 스위치를 두고 기본값은 꺼짐**으로 제안한다. 시나리오 선택이나 리셋 전에 고른 모드가 한 비행 내내 적용된다. 기존 설정 및 과거 자산에 새 필드가 없으면 꺼짐이다. `LegacyPerSurfaceCd0`와 같은 회귀 재현 목적이지만, 실시간 상태는 `ScenarioRunner`와 검증 호출에 전달하는 회차별 입력으로 둔다. 필요하면 기존 `HistoricalScope`가 회귀 옵션을 고정하고 종료 시 복구한다. 극선 선택과 바람 선택은 독립적이다.
- **꺼짐 경로는 현재와 비트 단위로 같아야 한다.** 0을 더하거나 빼는 새 산술도 우회하고 기존 초기화, 공력, 도달성, 추종 식의 연산 순서를 보존한다. 기존 명시적 0 벡터 설정도 유효 성분을 개별 비교하여 동일 경로를 탄다. 기체 고유의 난류 설정 및 시드는 기존과 같다. 동일 Unity 버전·입력·스텝에서 강체 위치·속도·자세, 경로 형식, 접지·정지 표본의 부동소수 비트와 결과를 대조한다. 기존 테스트 허용 오차와 별도로 검증한다.

## 2. 1549와 김리의 기상 입력

**1549.** FDR의 322°·12kt / 324°·14kt는 충돌 전후 항적에서 얻은 수평풍 관측이다. 풍속과 풍향 채널의 기록 간격 차를 보존한다. 고도 함수는 NTSB 성능 연구 그림 13의 고도 기준과 지원 구간을 먼저 확인한 뒤, 연구의 평활 수평 풍향·풍속을 채택할지 판정한다. 도표를 디지털화하면 좌표 대조와 판독 오차를 남긴다. FDR 항적·시간 표본은 곡선 검증에 쓰고 월드의 다른 위치나 다른 고도에 그대로 재생하지 않는다. 주변 LGA·센트럴파크 관측은 독립 대조로 쓴다. 연구의 수직풍 0은 연구 가정으로 별도 표기한다. 지원 범위가 실제 플레이 영역을 덮는지 확인되기 전에는 역사 풍장을 출시하지 않는다. 범위를 벗어난 후보의 도달 여유는 미평가로 표시한다. [관측·성능 연구 출처](WIND_RESEARCH.md#1549--사고-보고서-fdr-주변-항공기)

**김리.** 35,000ft 시작점과 전체 활공 항적은 풍장 미확인이다. 역사 프로필에는 미확인 상태를 기록하고 해당 시나리오의 바람은 꺼진 채로 둔다. 위니펙의 저층 관측과 접근 부근 지상풍은 장소·고도·시각을 유지해 자료로만 제공한다. 저층만 다루는 별도 검증이 필요해지면 관측 지원 구간 안에서 명시적으로 선택한다. 35,000ft까지 외삽하거나 중간층을 무풍으로 잇지 않는다. [위니펙 상층·김리 지상 관측](WIND_RESEARCH.md#김리--사고-보고서-지상-관측-위니펙-상층-관측)

## 3. 코드 변경 지점

현행 `linearVelocity`, `GetPointVelocity`, `Airspeed`, `SinkRate`, 초기 속도·반경·FAF·접수 속도 사용처를 기준으로 나열했다. 아래는 승인 뒤의 변경 계약이다.

| 파일·진입점 | 변경 계약 |
|---|---|
| `ScenarioData.cs`의 `WeatherData`, `ScenarioDefinition.StartVelocityWorld`·`StartRotation`·`FafDistanceFor`·`ApproachTimeLimitSec` | `startAirspeedMps`를 TAS로 명시한다. 기존 무풍 시작 방향으로 공기 기준 초기 벡터를 만든 뒤 풍장 적용 때에만 초기 위치·시각의 풍속을 더한다. 향후 FDR 지상 초기 속도를 직접 사용할 때는 별도 입력으로 명시한다. 방위, 공시 FAF/이설 진입단·착륙 폴리곤은 지상 기하로 유지한다. 비행 예산은 해결된 경로·최종 접근·여유 구간의 **시간**을 받는다. `touchdownSpeedMps`의 TAS를 지상 속도의 하한으로 사용하지 않는다. |
| `HudsonScenario.Create`, `GimliScenario.Create`, `ScenarioRunner.ResetToStart`·`LogGeometry`, `SceneBootstrap.ResetToStart` | 시나리오는 풍장과 자료 상태만 제공한다. 리셋에서 이번 회차 모드·기준 시각을 초기화하고 같은 입력을 기체·도달성·검증 경로에 전달한다. 런타임 기록은 TAS와 GS를 명시한다. `LogGeometry`의 거리/L/D는 무풍 기준으로서 이름을 구분하고 풍장이 선택되면 풍장 평가 결과를 사용한다. 훈련 씬은 현 무풍 초기화를 사용한다. |
| `DitchingAircraft.cs`의 `Airspeed`·`SinkRate`·`ApplyAerodynamics`·`BestGlideSpeed` | 공기 기준 3D 속도/TAS와 월드 3D 속도/수평 GS를 명시적으로 제공한다. 강하율 속성은 월드 기준 의미를 보존한다. 패널의 위치·회전 속도를 보존한 채 국소 풍장을 샘플링한다. 패널 동압·받음각·옆미끄럼각에 공기 기준 유속을 넘긴다. 밀도는 현 모델의 대기 고도를, 정적 익형과 기체 극선은 공기 기준 입력을 사용한다. `BestGlideSpeed`는 계속 TAS를 반환한다. |
| `DitchingAircraft.cs`의 `UpdateGlideRatio`·`PostStep`·`MechanicalEnergy`·`RunEnergyGuard`·`EnergyDump`·`MaxApproachSpeed`·`UpdateFixedDeltaTime`·`ApplyWaterForces`·`ResultReport`·`ResetRun` | 현재/3초 활공비는 지상 궤적 기준 값으로 표기한다. 항공 에너지 예측과 강체 역학에너지를 각각 기록한다. 감속 G·정지·예정 침투·슬래밍과 에너지 가드는 현재 지상/수면 기준을 유지한다. 접지 시 TAS와 월드 속도, 필요 시 수면 상대속도를 같은 스텝에서 따로 저장하고 재시작에서 함께 초기화한다. 시간 스텝은 지상·수면에 대한 접근에 맞춰 유지한다. |
| `Aero.cs`, `AeroAnalysis.cs`, `Perturbation.cs`, `AircraftSpec.cs`·`B767Spec.cs`·`RegressionInputs.cs` | `AeroSurface.ComputeForceBody`의 입력은 이미 몸체 기준 상대유속이다. 익형, 대기, 기체 해시, `touchdownSpeedMps` 공력 기준 값을 그대로 사용한다. 극선·트림·제원 프로브에는 기상 상태를 전달하지 않는다. 기존 `TurbulenceField.Sample`은 별도 국소 교란으로 유지하며 평균풍 자료로 합쳐 저장하지 않는다. |
| `DubinsPath.SolveCompass`·`AllCandidates`·`BuildSegments`·`TurnRadius`·`TurnSinkMultiplier` | 기존 공기 기준 원호·직선을 재사용한다. 일정 수평풍의 경우 후보별 비행시간 `T`에 따른 표류 `W·T`를 끝점에서 빼 공기 기준 해와 일치하는 `T`를 찾는다. 종단 지상항적은 크랩각으로 공기 기준 방향을 유도한다. 고도별 풍장에는 같은 제어 모양을 초기 후보로 써서, 공기 기준 선회와 지상 위치를 적분하고 경유점·종단 조건을 푼다. 무풍에서 기존 해를 그대로 반환한다. |
| `DubinsReachability.Evaluate`·`EvaluateSite`·`EnergyHeight`, `TerrainPolygon`의 활주로 끝점·진입단·채널 함수 | 시작 운동에너지와 접수 기준 감속 항은 TAS 기준이다. 각 후보의 공기 기준 손실은 선회 강하와 비행시간을 적분하고, 지상 위치·고도·방위·필요 잔여 에너지를 함께 전달한다. `fafD / bestLD`는 바람 켬에서 진입단까지 실제 통과하며 소모할 고도로 대체한다. 같은 수로 거리의 순풍·역풍 노출 시간이 달라지므로 `remainingAlongM / L/D`도 통과 시간으로 평가한다. 착수·활주로 폴리곤과 이설 진입단 계산은 지상 기준이다. |
| `DubinsMarginTracker.Recompute`, `GlideRing`의 `LateUpdate`·`BestGlideReachEnergy`, `ScenarioHud`, `DitchingHud.OnGUI` | 트래커는 위치, 실제 지상항적, 기수, 공기 기준 진행방향, TAS를 구분해 평가에 전달한다. 풍장 켬의 도달 표시에는 방위별 지상 도달 경계를 쓰며 원형 반경 표기를 갱신한다. 순간 지상 활공비의 숫자와 극선 L/D를 구분한다. 계기에서는 TAS/GS, 월드 강하율, TAS 기준 최적속도 편차, 접지 두 속도를 이름과 단위로 표기한다. `ScenarioFlightAlerts.FixedUpdate`는 TAS→CAS 근사와 지상 수직 강하율을 각각 읽는다. 자세계·추격 카메라·지면 표식·전파고도·착지 판정은 자세/지상 폴리곤을 계속 사용한다. |
| `GlideAutopilot`의 `CurrentHeadingDeg`·`HeadingToward`·`SteerToHeading`·`SteerToPoint`·`CommitPath`·`Project`·`TryMeasurePlan`·`SteerAlongDubins`·`SteerFinal`·`Flare` | 기수 지령과 지상항적 지령을 구분한다. 반경에 쓰는 `radiusReferenceSpeedMps`는 TAS다. 계획의 기준 궤적은 적분된 지상 경로로 받아서 현재 지상점의 투영·진행률·횡편차를 구한다. 경로의 공기 기준 선회로 뱅크 선행 제어를 주고, 지상 항적 오차·풍보정 방위를 피드백에 쓴다. 활주로와 수로 최종 유도 및 점 조준은 지상 전방 속도로 응답 시간→조준 거리를 환산한다. 플레어 시작의 지상 기준 최저점 고도와 자세 유지 PD를 보존하며, 풍장 켬의 TAS·받음각·접지 강하율·남은 지상 거리를 함께 측정한다. |
| `DitchSimHarness.Create`·`Step`·`Collect`, `RunResult`, `Verification`의 비행·플레어·실속·감속 계측 | 이미 월드 속도로 생성하는 범용 하네스와 시나리오 TAS 초기화를 분리한다. 순수 극선/수면·기체 검증은 명시적 무풍이다. `Step`의 수치 발산과 감속 G는 강체 값, `Collect`와 결과 `impactSpeed`는 TAS 및 충격 기준 속도를 구분한다. 플레어 최저 속도·실속 로그·기체 초기 자세 프로브는 TAS, 정지 시점·강하율·도달 거리 로그는 월드 기준이다. |
| `DubinsVerification`의 `Probe`·`VerifyDubinsReachability`·`BestPerDirection`·`ScanDecisionDelay` 및 세밀 스캔·기하/FAF/민감도 검증 | 극선 프로브는 무풍이고 시작 조건 평가에는 공기 기준 기수와 TAS를 쓴다. 지연 중 나온 `linearVelocity`의 방위는 지상항적이며 시점·공기 기준 방향과 구분한다. 도달성 호출은 실제 시나리오 풍장, 예측 필요 시간, 후보별 결과를 공통으로 받는다. `GimliVerification.VerifyDubins`·`GroupBestAt`의 비교 실험은 명시적 무풍 또는 독립 실험 입력으로 고정한다. |
| `ScenarioVerification`의 `FlyStraight`·`RunwayTrace`·계획 추종 진단과 완주/접근/회항·지연·요격 검사, `RiverCapacityVerification`의 `FlyAlongRiver`·`Verify`·`VerifyAbsorbCriterion`·`VerifyHudCost` | 실제 추종과 계획에 같은 풍장을 공급한다. 강하율·접지 위치·계획길이/경과시간·활주로 진입 횡편차는 지상 기준이며, 의사결정 속도·기체축 상대유속 진단은 공기 기준이다. 비행 시간 상한과 흡수 한계는 같은 풍장 경로의 시간 예측으로 계산한다. `VerificationTests` 및 `GoldenValues`는 기존 무풍 실행과 선택적으로 켠 풍장 실험을 각각 호출한다. |

원호 경로의 공기 기준 반경은 `Va²/(g tan φ)`를 사용한다. 일정 풍장에서도 지상 궤적은 원호와 다르므로, 선회 비용과 지상 추종에 같은 반경을 그대로 쓰지 않는다. 목표 지상항적 단위벡터 `t`의 진행 가능 속도는 `W·t + sqrt(TAS_xz² − |W_perp|²)`로 구한다. 실수가 아니거나 0 이하이면 그 항적을 유지하며 전진할 수 없다. 일정 TAS의 구간 추정에서 `worldClimb = W.y − airSink`이고, 수평 손실과 수직풍을 시간축에서 합산한다. TAS를 바꾸거나 시어에 따른 에너지 과도 응답을 다룰 때는 공기 기준 운동에너지와 풍속 변화 항을 추가로 계산한다.

## 4. 바뀔 황금값과 보존할 황금값

| 검증·필드 | 예측 |
|---|---|
| A320 세 스냅샷의 `dubinsHudsonM`, `dubinsLgaM`, `dubinsTebM`(T22) | 바람 켬에서는 구간 시간이 달라져 고도 여유, 최선 경로·뱅크·활주로 방향이 달라질 수 있다. 별도의 1549 풍장 값으로 측정한다. |
| `lgaDelayCrossSec`(T25·T49), `fullRunTouchX/Z`, `fullRunFlightTime`, `fullRunGrade`(T14) | 지연 중 표류·회항 시간·플레어와 충격 속도가 달라질 수 있다. 등급 변화의 방향은 실비행 측정으로 확인한다. |
| `riverMaxAbsorbM`, `absorbBudgetM`, `absorbLastOkM`, `absorbFirstFailM`(T31·T32) | 수로 축의 풍속과 착수까지 남은 시간에 따라 바뀌는 후보 값이다. |
| T46의 `ExpectedDubinsWinnipegM/GimliM` 6개, T50·T53·T55·T56의 계획/접지·FAF/진입단 진단 | T46은 김리 역사 풍장이 비활성이라 기존 값과 단언을 보존한다. 향후 승인 받은 별도 풍장 사례에서는 재측정한다. T50의 네 B767 후보와 기존 실패 단언을 보존한다. 1549 풍장 시험에서는 해당 경로, 시간, 속도, 여유를 병행 기록한다. |
| A320 `bestLD`, `bestSpeedMps`, `bestTrimDeg`, `glideRatioMeasured`, `stallStaticPeakAlphaDeg`, `stallDynamicPeakAlphaDeg`, `matrixMaxG[8]`, `deterministic` | T2/T2A·T3·T5·T6의 무풍 기체 기준이므로 값과 테스트 문턱을 보존한다. T3 동적 11.5859137°와 허용 오차 10⁻⁶°를 유지한다. 풍장 켬 결정론은 같은 설정에서 별도로 확인한다. |
| T42·T43 `ExpectedContentHash`, T44 계열 `WingOnlyLD` 및 `MeasuredBestLD/MeasuredGlideRatio/MeasuredBestSpeedSeaLevel`와 두 과거 극선 값, T1B·T8B G 배열·라벨 | 기체와 정지 수면의 기준으로 보존한다. |
| 바람 꺼짐일 때 전체 A320 세 스냅샷, 김리 세 극선, 기존 T50의 아홉 후보 | 경로·접지·시각·분류까지 동일해야 한다. 위 표의 풍장 켬 값은 새 별도 실행으로 보존한다. 기존 숫자 갱신이나 허용 오차 완화의 근거로 사용하지 않는다. |

## 5. 승인 후 검증 순서

1. 무풍 비트 동일성 시험과 같은 크기 역풍/순풍/횡풍의 속도·초기화 시험을 먼저 추가한다. 바람 켬의 분리와 표류 시험은 기존 구현에서 실패시켜 수치를 남긴다. 관측·기하 단위 변환과 수면 상대속도/정지 판정을 독립 확인한다.
2. 동일 TAS에서 직선 공기 기준 하강과 순·역풍 지상거리, 횡풍 크랩, 일정풍 원호의 적분 종단, 전진 불가 사례를 검증한다. 이후 FAF 지상 통과·도달 에너지·자동조종 및 플레어와 수로 소진을 검증한다. 기존 허용치를 목표로 삼아 두 모드의 결과를 기록한다.
3. 검증된 1549 프로필이 확보됐을 때만 역사 풍장과 새 시나리오 황금값을 평가한다. 수준·시간별 자료 부족은 개별 상태로 드러낸다. CVR에 확인된 15:28:45 PWS 예측 경보와 반응형 WINDSHEAR 설계는 별도로 관리한다. 실제 시어 발생이나 임계값을 풍향·풍속 두 표본에서 역산할 근거는 없다. [1549 경고 기록](HUDSON_1549_ALERTS.md) · [반응형 WINDSHEAR 조사](WIND_RESEARCH.md#windshear-설계안)
