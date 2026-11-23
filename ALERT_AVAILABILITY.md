# 기체별 경고 가용 조건과 반응형 WINDSHEAR

## 1549와 김리의 전원과 조종법칙

1549의 설정은 APU 기동 후의 주 전원과 정상 조종법칙을 사용한다. NTSB §1.6.3 및 결론 14에 따르면 APU가 주 전원을 공급했고 정상 조종법칙의 받음각 보호가 유지됐다. 게임의 STALL 음성은 이 조건에서 억제한다. EGPWS 강하율·착륙 구성·뱅크 경고는 플레이 중 계측으로 평가한다. CVR의 발동 내역은 근거 자료로 보존한다. [NTSB 최종보고서](https://www.ntsb.gov/investigations/AccidentReports/Reports/AAR1003.pdf) · [1549 경고 근거 기록](HUDSON_1549_ALERTS.md)

1549의 역사 콜아웃 메뉴는 확인된 1,000ft를 사용한다. 마지막 저고도 콜아웃은 50ft/30ft가 불확실해 특정 문턱을 선택하지 않았다. 다른 기체로 검증할 때와 일반 설정에서는 Honeywell 문서의 기존 게임 콜아웃 메뉴를 사용할 수 있다. [CVR pp. 40–47](https://data.ntsb.gov/Docket/Document/docBLOB?FileExtension=.PDF&FileName=Cockpit+Voice+Recorder+12+-+Factual+Report+of+Group+Chairman-Master.PDF&ID=40314365) · [Honeywell Mode 6](https://skybrary.aero/sites/default/files/bookshelf/3364.pdf)

캐나다 조사위원회 보고서 Part III C.2, pp. 99–100은 김리 수동 활공 중 주 전원 상실과 예비 계기 네 개의 작동을 확인했다. Part II의 조사 기록에 따르면 CVR과 FDR도 두 엔진 정지 후 전력이 끊기면서 멈췄다. 기체의 예비 전원에서 GPWS·전파고도 콜아웃·스틱 셰이커 각각에 전원이 공급됐는지는 확인하지 못했다. 김리 역사 설정의 예비 전원에서는 근거가 부족한 경고의 음성과 발동 표시를 보수적으로 억제한다. B767 기체의 명목상 지원 경고와 스틱 셰이커는 기체 데이터에 남기고, A320식 조종법칙은 적용하지 않는다. [캐나다 조사위원회 최종보고서](https://www.faa.gov/sites/faa.gov/files/2024-12/AirCanada143_C-GAUN.pdf)

## 반응형 WINDSHEAR 문턱 조사

FAA AC 25-12 §6d(1)(ii)는 잔여 기체 성능과 난류 오경보를 함께 고려하고 해당 기체·엔진 조합에서 분석과 시뮬레이션으로 문턱을 입증하도록 한다. 여기서 언급한 상승 구배 15% 손실은 추력 기반 회피 조건에서 경험적으로 주의를 요구하는 범위이며 무추력 활공의 고정 문턱으로 제시되지 않았다. NASA의 F-factor 평균값 0.105도 150kt·1km 수평 경로의 **전방 탐지** 인증 자료 정의다. NASA의 별도 적분 연구는 항공기 성능 한계와 평균 구간에 따라 위험도가 달라짐을 다룬다. 무추력 A320·B767 활공에 전용할 수 있는 발동 문턱과 지속시간은 확인되지 않아 반응형 경고를 보류한다. [FAA AC 25-12](https://www.faa.gov/documentLibrary/media/Advisory_Circular/AC_25-12.pdf) · [NASA 전방 탐지 시험 자료](https://ntrs.nasa.gov/citations/19950006791) · [NASA 적분 F-factor 연구](https://ntrs.nasa.gov/citations/19940022090)

15:28:45의 1549 CVR 사건은 전방 예측형 PWS다. FDR의 두 수평풍 관측과 함께 읽어도 항공기 위치에서 실제 시어를 통과했는지는 확인되지 않는다. 일정 수평풍을 적용한 풍장에서는 평균풍의 공간·시간 변화가 없으므로 시어 경보 검증 자료로도 쓰지 않는다. [CVR 녹취](https://data.ntsb.gov/Docket/Document/docBLOB?FileExtension=.PDF&FileName=Cockpit+Voice+Recorder+12+-+Factual+Report+of+Group+Chairman-Master.PDF&ID=40314365) · [FAA AC 20-182A](https://www.faa.gov/documentLibrary/media/Advisory_Circular/AC_20-182A.pdf)

## 변경 전 검증

T60의 1,001→999ft 하강에서 두 시나리오 모두 1,000ft 콜아웃이 발동했다. 이어 499ft, 3,100ft/min, 240kt, 뱅크 45°, 받음각 16°에서 두 시나리오 모두 여섯 경고가 활성이고 STALL이 선택됐다. 김리에서는 셰이커 상태도 `True`였다. 1549의 정상 조종법칙과 김리의 예비 전원을 적용하는 새 검증 두 건이 모두 실패했다. [변경 전 NUnit](Logs/archive/wind/additional-red.xml.gz)

변경 후 1549는 1,000ft를 콜아웃했고 499ft에서 PULL UP이 우선이었다. TOO LOW TERRAIN, SINK RATE, BANK ANGLE도 활성 상태였다. 김리의 같은 입력에서는 활성 경고 0개, 콜아웃 0건, 셰이커 미발동이었다. 기존 수치 시험 55건, 새 T60 두 건, T59 HUD 창 모드까지 58건 모두 통과했다. T59는 일반 경고 프로필을 명시해 기존의 여섯 경고와 우선순위 조건을 재현했다. HUD 겹침은 0픽셀이었다. [변경 후 NUnit](Logs/archive/wind/historical-alerts.xml.gz)
