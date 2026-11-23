# 1549 조류 충돌 이후 경고 기록

NTSB 최종보고서 §1.1과 부록 B, 공개 도킷의 CVR 사실보고서 pp. 37–47 및 정오표, 운항·인적요인 도킷 2EE를 대조했다. 시각은 당시 뉴욕 현지 표준시(EST)다. 조류 충돌음은 15:27:11경, CVR 종료는 15:30:43.7이다. 각 시각은 녹취에서 해당 사건을 찾는 데 쓴다. [NTSB 최종보고서](https://www.ntsb.gov/investigations/AccidentReports/Reports/AAR1003.pdf) · [CVR 사실보고서와 녹취](https://data.ntsb.gov/Docket/Document/docBLOB?FileExtension=.PDF&FileName=Cockpit+Voice+Recorder+12+-+Factual+Report+of+Group+Chairman-Master.PDF&ID=40314365) · [CVR 정오표](https://data.ntsb.gov/Docket/Document/docBLOB?FileExtension=.PDF&FileName=Cockpit+Voice+Recorder+12+-+Errata+1-Master.PDF&ID=40323431)

## 전력 상태

양쪽 엔진의 추력이 거의 모두 소실됐다. 기장은 CVR 15:27:21.3에 APU를 시작한다고 말했다. 15:28:14에 부기장이 비상 발전기 상태를 확인했고 15:28:19에 기장이 온라인이라고 답했다. 회수한 RAT는 전개 상태였다. NTSB 결론 14는 조기 APU 기동이 주 전원의 가용성과 **정상 조종법칙 및 비행영역 보호의 유지**에 기여했다고 명시한다. 추력 소실 이후 전 구간을 RAT 단독으로 가정할 근거는 없다. 경고 목록을 만들 때 개별 버스의 인가 시각도 이 대화만으로 추정하지 않는다. [최종보고서 §1.1·1.6.5·2.3.1 및 결론 14](https://www.ntsb.gov/investigations/AccidentReports/Reports/AAR1003.pdf)

## 확인된 작동

| 시각 EST | 계통 | 기록 |
|---|---|---|
| 15:27:22부터 | FWC | 단발·반복 차임. 15:27:26.5에 기장 사이드스틱 우선권 콜아웃. 15:29:27, 15:29:37, 15:30:15에 지속 반복 차임이 시작됐다. 녹취만으로 각 차임의 개별 ECAM 원인은 판정할 수 없다. |
| 15:28:36, 15:28:59, 15:29:05 | TCAS | 교통 경보, 수직속도 감시 지시, 충돌위험 해제. 최종보고서는 헬리콥터와의 근접을 확인했다. |
| 15:28:45 | PWS | 기상 레이더의 전방 예측형 윈드시어 경보. CVR 출처 열에 PWS로 기록됐다. 사고기 위치에서 실제 시어를 만났는지와 당시의 시어 강도는 확인되지 않았다. |
| 15:29:14.9 | GPWS | 1,000ft 고도 콜아웃. |
| 15:29:37·41·43, 15:30:04 | GPWS Mode 4 | TOO LOW TERRAIN. |
| 15:29:45·48, 15:30:13·15·23 | EGPWS | CAUTION TERRAIN. |
| 15:29:49·55, 15:30:24부터 | GPWS/EGPWS 지형 경보 | TERRAIN과 PULL UP, 이어 반복 PULL UP. 도킷 2EE가 15:29:49·55를 Mode 2로 식별했다. 15:30:24의 경보는 녹취와 도킷에서 EGPWS 지형 경보로 기록된다. 게임의 PULL UP 판정은 Mode 1 강하율 분기다. |
| 15:30:06 | GPWS Mode 4 | TOO LOW GEAR. |
| 15:30:41.1 | GPWS | 저고도 콜아웃. 본문은 50ft로 표기하고, 각주 15와 CVR 원문은 50/30ft를 구별하기 어렵다고 명시한다. |
| 15:30:42 | FWC | RETARD 콜아웃. |

[CVR pp. 38–47](https://data.ntsb.gov/Docket/Document/docBLOB?FileExtension=.PDF&FileName=Cockpit+Voice+Recorder+12+-+Factual+Report+of+Group+Chairman-Master.PDF&ID=40314365) · [NTSB 도킷 2EE, p. 2](https://data.ntsb.gov/Docket/Document/docBLOB?FileExtension=.PDF&FileName=Operations%2FHuman+Performance+2EE+-+Addendum+1%3A+GPWS-Master.PDF&ID=40319546) · [FAA 예측형 윈드시어 경보 분류](https://www.faa.gov/documentLibrary/media/Advisory_Circular/AC_20-182A.pdf)

## 확인되지 않은 작동

- **SINK RATE, BANK ANGLE, TOO LOW FLAPS, 반응형 WINDSHEAR**는 사고 구간의 녹취와 경보 분석에서 식별되지 않았다. 250ft는 조종사 육성으로 기록됐다. 1,000ft와 마지막의 불확실한 저고도 콜아웃 외에 게임 메뉴의 개별 고도 숫자가 모두 울렸다고 볼 근거는 없다. [CVR pp. 37–47](https://data.ntsb.gov/Docket/Document/docBLOB?FileExtension=.PDF&FileName=Cockpit+Voice+Recorder+12+-+Factual+Report+of+Group+Chairman-Master.PDF&ID=40314365)
- **STALL 음성**은 녹취에서 확인되지 않는다. FDR 10B의 `Stall Warning` 채널은 충돌 직후 15:27:11.561부터 마지막 표본 15:30:42.561까지 유효 표본 212개 모두 미발동이다. NTSB가 분석한 최종 접근의 알파 보호 작동은 실속 경보와 별개다. A320에는 B767형 조종간 셰이커에 해당하는 저속 촉각 신호가 없다. [FDR 사실보고서 표 1·도표 8](https://data.ntsb.gov/Docket/Document/docBLOB?FileExtension=.PDF&FileName=Flight+Data+Recorder+10A+-+Factual+Report+of+Group+Chairman-Master.PDF&ID=40312608) · [FDR 10B 원본 ZIP](https://data.ntsb.gov/Docket/Document/docBLOB?FileExtension=zip&FileName=Flight+Data+Recorder+10B+-+Attachment+1+-+Tabular+Data-Master&ID=40311997) · [최종보고서 §1.16.1·2.7](https://www.ntsb.gov/investigations/AccidentReports/Reports/AAR1003.pdf)
- **SPEED 계열 저에너지 음성**은 NTSB가 미발동으로 분석했다. 해당 기체의 구성·고도·GPWS 억제 규칙이 근거다. 녹취의 FWC 차임을 이 음성으로 해석할 수 없다. [최종보고서 §1.6.4·2.7.1](https://www.ntsb.gov/investigations/AccidentReports/Reports/AAR1003.pdf)

## 시나리오 데이터 판단

**기체·시나리오별 경고 프로필을 데이터로 둘 가치가 있다.** 프로필에는 기체가 지원하는 경고 모드와 콜아웃 메뉴, 전원·조종법칙·착륙 구성 등 발동 가능 조건을 넣는다. 사고 기록의 발동 확인 상태와 시각은 근거 메타데이터로 둔다. 플레이에서는 현재 비행 조건을 평가한다. 한 항적에서 미발동이었다는 이유로 그 기체의 기능 전체를 끄면 다른 접근에서 필요한 경고까지 사라진다.

1549의 역사 프로필은 실측 근거가 있는 1,000ft와 50/30ft 미확정 항목을 구분해 기록할 수 있다. A320용 셰이커 제외는 기체 특성으로 표현하고, 저에너지 음성 억제와 정상 조종법칙은 해당 입력을 모델링한 뒤 적용한다. 역사적 Mode 2 PULL UP에는 지형 폐쇄율 경보 설계가 필요하다. PWS는 반응형 WINDSHEAR와 다른 경보 채널로 다룬다. 전원별 가용성을 데이터로 두려면 실제 APU·RAT·버스 동작을 먼저 확인해야 한다. [NTSB 최종보고서 §1.6·2.7](https://www.ntsb.gov/investigations/AccidentReports/Reports/AAR1003.pdf) · [FAA 예측형 윈드시어 경보 분류](https://www.faa.gov/documentLibrary/media/Advisory_Circular/AC_20-182A.pdf)
