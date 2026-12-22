# 엄마 AI가 5분의 준비를 판정하는 방식

2026-12-22 · 통합 [House 씬](../Assets/Scenes/House.unity) · 기준 커밋 `a650f8e` 이후의 로컬 변경 포함 · 검토 및 재현 기록

## 구현 후 기준

‘수정 전 리뷰’부터는 당시의 기록이다. 부록 코드는 지금의 상태 필드에 맞췄다. 독립 공략이 가능하도록 귀가 점수는 첫 거실 확인까지의 기분으로만 사용한다. 고양이 설명은 털·계기·사고 직후 목격을 모두 갖춰야 파손 의문이 풀린다. 무례는 세 번, 욕설은 한 번에 들킨다. 강제로 들키면 실패하고, 반쯤 들킴과 고백을 포함한 나머지 결말은 최종 의심도 30점부터 실패 컷신을 재생한다. 30점 미만은 성공 컷신을 재생한다.

- 파편 위치, 식물 종류, 흙의 장소와 수거 단계, 빨래 ID를 확인한다. 거실 바닥에 파편을 둔 채 교체하면 파손을 묻는다. 숨긴 파편은 발견 전까지 반영하지 않는다.
- 로봇청소기에 가동·정지 조작과 사용 기록을 추가했다. 장난감 배치와 도색은 통합 전까지 공략 안내에서 제외한다. 같은 색 화분은 덧칠 증거가 아니다.
- 답변 판독 실패 뒤에는 원래 질문을 유지한 채 오프라인 선택지로 전환할 수 있다. 첫 대화부터 키 없이 선택할 수도 있다.
- [현행 규칙과 조작법](MomHomecoming.md#엄마가-확인하는-준비) · [판정 회귀 테스트](../Assets/Editor/MomPreparationValidation.cs) · [통합 씬 검사](../Assets/Editor/HouseMomSequenceValidation.cs)

### 변경 후 재검증

부록의 28개 고정 사례와 흙 청소 사례 5개를 현재 C# 코드로 다시 실행했다. 아래 점수는 표에 적힌 선택과 부록의 기본 답변을 쓴 결과다. 첫 리뷰의 ‘가능한 최선의 엔딩’과는 기준이 다르다.

| 준비와 답변 | 변경 후 결과 | 이유 |
|---|---|---|
| A01 아무것도 하지 않고 추측만 반복 | 반쯤 들킴 60 | 파손이 남는다. |
| Cat-60·100·120 거실 파편, 털, 열린 창문, 바람과 목격 설명 | 해피 0 | 거실 확인 후 45 → 25 → 0으로 내려간다. 목격 없이 끝내면 25점이어도 반쯤 들킨다. |
| A05 파편을 숨긴 빈 탁자에서 베란다 토분 위치만 맞힘 | 반쯤 들킴 50 | 토분 확인으로 탁자 위 화분의 분실은 해소되지 않는다. |
| A10·A11 같은 색 화분에 몬스테라, 파편 은닉, 필레아를 흙 화분에 옮김 | 빨래 5벌 수납 시 해피 0, 4벌 수납 시 들킴 65 | 마지막 한 벌이 손에 있으면 베란다에서 빈자리와 옮겨 심은 필레아를 발견한다. |
| A12·A17 수리한 화분이 비었거나 필레아가 심겨 있음 | 모두 들킴 30 | 식물 이상은 끝까지 확인한다. |
| A15·A16 본드가 보이고 추측만 하거나 베란다 토분 위치를 맞힘 | 모두 반쯤 들킴 30 | 본드 자국은 그대로 남는다. 수리 사실을 인정하면 고백으로 끝난다. |
| S1 바닥에 흙, 소파 밑에 파편 | 27 → 60, 반쯤 들킴 | 흙 20점과 청소기로 발견한 은닉 40점이다. |
| S2 쓰레받이에 수거 / S3 쓰레기통에 폐기 | 27 → 0 / 25 → 0, 모두 해피 | 거실 청소를 생략한다. 폐기 보상 2점은 귀가 전에 한 번만 반영된다. |
| S4 폐기 후 일반 쓰레기 하나 남김 | 27 → 40, 반쯤 들킴 | 청소기가 숨긴 파편을 꺼낸다. |
| S5 교체 후 거실 바닥에 파편을 남김 | 25 → 60, 반쯤 들킴 | 청소기를 켜기 전에 바닥 파편부터 묻는다. |

Unity 6000.7.1f1의 임시 프로젝트에서 House 씬으로 `RunInteractions`, `RunMeter`, `RunDuringRepair`를 실행해 모두 통과했다. 흙이 쏟아지는 중에 저장한 상태, 수거, 쓰레받이 반납, 폐기와 마지막 옷을 손에 든 상태를 실제 상호작용으로 확인했다. 빈 키로 로컬 실패를 재현했다. 답변을 다시 보내거나 선택지로 바꿔도 판정 전에는 횟수가 차감되지 않고, 대사를 다듬는 요청이 실패하면 이미 판정한 답변과 원래 대사가 유지된다.

임시 프로젝트를 열 때 Unity 에디터의 검색 인덱스 초기화에서 `UnityEditor.Search.SearchDatabase` 예외가 기록됐다. 세 검사는 모두 종료 코드 0으로 끝났다. 실제 외부 AI 응답과 독립 실행 빌드는 확인하지 않았다.

## 수정 전 리뷰

**현재 가장 유리한 공략은 원래 화분을 깨끗하게 붙이는 것이다.** 식물을 안 심어도 통과할 수 있다. 반면 고양이 탓을 완전히 입증하거나 겉모습을 똑같이 복구해도 귀가 점수가 30 이상이면 해피엔딩에 갈 수 없다. 파편을 얼마나 잘 숨겼는지도 판정이 일관되지 않다.

우선 눈앞의 단서를 정확히 기록하고, 답변이 실제로 설명한 의문만 풀리게 해야 한다. 그다음 수리·교체·고양이 공략에 필요한 집안일의 양을 조정하는 순서를 권한다. 아래 점수는 현재 동작을 기록한 값이다. 검토 당시에는 변경안 적용 전이었다.

## 검토 범위와 근거

- 비교한 자료는 [엄마 AI 기획](../jam/MOM_AI.md), [판정 데이터와 예시](../jam/MOM_AI_DATA.md), [통합 라운드 설명](MomHomecoming.md), [화분과 고양이 명세](../jam/SPEC.md)다. 초기 점수 하한처럼 문서마다 다른 기준은 설계 결정으로 구분했다.
- **판정 재현**은 실제 C# 파일 6개를 메모리에서 컴파일하고 준비 상태와 구조화된 주장을 직접 넣은 고정 사례 28개다. 표의 결과는 해당 답변 순서에서 나온 엔딩이다. 가능한 최선의 엔딩이나 실제 승률을 뜻하지 않는다.
- **씬·코드 추적**은 플레이어 입력부터 귀가 상태가 만들어지는 경로를 확인한 결과다. 흙 청소는 기존 로컬 Unity 검증 로그로도 대조했다. 이번 검토에서 Unity를 새로 실행하거나 게임의 대화 API를 호출하지 않았다. 자연어가 해당 주장으로 분류될 확률, 300초 안에 조작을 마칠 수 있는지는 별도 플레이 검증이 필요하다.

### 독립 검토 결과

| 검토 | 핵심 의견 | 취합 결과 |
|---|---|---|
| 앞선 세션의 코드 검토와 사용자가 전달한 무작위 답변 실험 | 점수 하한, 빈 화분, 파편 은닉, 무관한 위치 주장, 준비할 수 없는 공략 | 공통 지적은 아래 사례로 재검증했다. 무작위 실험의 원본 입력과 실행 기록은 없어 최선값과 빈도는 인용하지 않았다. |
| GPT-6.3 Astra 독립 세션 | 실제 C# 판정 5개 파일을 컴파일했다. 긍정과 부정의 동일 처리, 빨래 중 고백 누락, 마지막 한 벌을 손에 든 상태, 수리 후 필레아 통과를 지적했다. | A05·A06, A11·A13, A17에 반영했다. |
| Claude Opus 5.6 높음 독립 세션 | 코드와 씬을 읽어 판정 하한과 기획 충돌, 파편을 숨기면 더 불리한 경우, 청소기와 장애 대응을 지적했다. 빨래 5벌·흙·쓰레기 7개를 정리하는 교체 공략을 제시했다. | A18·A19에서 위치만 바꿔 역전을 확인했다. 깨끗한 수리만으로 25점이 되는 경우도 A20에서 확인했다. |

두 독립 세션에는 앞선 평가 내용을 전달하지 않았다. 공통적으로 유지할 장점은 귀가 시 상태 동결, 도착 후 관찰, 창문을 닫은 뒤의 서늘한 방, 빨래와 베란다 방문의 연계다. [API 응답 검증](../Assets/Scripts/MomAI/MomAIProtocol.cs#L361)은 원문과 단어장을 대조하고 최종 승패는 C# 코드가 판정한다.

## 기존 평가에서 결론이 달랐던 부분

| 쟁점 | 현재 작업본의 판정 |
|---|---|
| 수리해야만 흙이 사라지는가 | [수리 완료 시에도 흙이 사라지며](../Assets/Scripts/PlanterPrototype/BreakablePlanter.cs#L332), 수리 전에도 쓰레받이로 담을 수 있다. 담는 순간 바닥 관찰에서 사라지고 쓰레기통에 비울 때 2점을 한 번 차감한다. [상호작용 검증 코드](../Assets/Editor/HouseMomSequenceValidation.cs#L646)와 기존 로컬 로그 `Logs/HouseInteraction-2.log` 890, 940, 972, 1308행에서 확인했다. |
| 집안일을 하나라도 빼면 실패하는가 | 파손 1회, 수리 0회 기준으로 쓰레기 9개와 빨래 5벌만 넣으면 27점, 흙 한 묶음까지 버리면 25점이다. 흙까지 버리고 빨래 한 벌을 빼면 28점이다. 다만 널린 옷이 남으면 베란다 방문으로 추가 단서를 볼 수 있다. |
| 소파에 전부 숨기면 무조건 들키는가 | 고정된 70점 엔딩은 재현되지 않았다. 털과 추가 해명 없이 바닥을 청소하면 60점 반쯤 들킴(A04), 쓰레기 하나가 남아 청소기가 파편을 꺼내면 60+40으로 100점 들킴(A07)이다. 모순이나 태도 등 별도 종료 조건으로 100점 미만에서도 들킬 수 있다. |
| 본드 자국은 말로 풀 수 없는가 | 정상적으로 본드 자국을 설명하는 전용 해소 경로는 찾지 못했다. 무관한 베란다 화분의 위치를 확인하는 허점으로 30점에서 23점으로 내려가기도 한다(A15·A16). |
| 고양이 탓은 반드시 세 단계가 필요한가 | 털·계기·직후 목격이 모두 있어야 파손 의문이 닫히는 경로가 있다. 그러나 털과 계기만으로 의문이 25점이 되면 미해결 상태로도 답변을 소진해 해피가 가능하다(A03). |

## 준비에 따른 실제 엔딩

기본적으로 모순과 벌점이 없고, 명시한 답변 뒤에는 ‘고양이가 깼을 것 같다’는 같은 추측을 반복했다. 빨래 답변은 별도 표시가 없으면 수거를 주장하지 않았다. **귀가 점수**는 정리와 수리 직후의 값이고 **최종 점수**는 관찰과 대화까지 반영한 값이다.

| 사례 | 준비와 답변 | 귀가 → 최종 | 관찰과 엔딩 |
|---|---|---|---|
| A01 | 아무것도 정리하지 않음 | 60 → 60 | 파손을 6번 질문한 뒤 반쯤 들킴 |
| Cat-25·60 | 털, 열린 창문, 바람에 놀랐다는 설명, 직후 목격 | 25 → 25 / 60 → 60 | 같은 해명에 해피 / 반쯤 들킴 |
| Cat-29·30 | 위 조건에서 하한만 변경 | 29 → 29 / 30 → 30 | 해피 / 반쯤 들킴 |
| Cat-99·100·120 | 하한 경계와 중복 파손을 가정 | 99 → 99 / 100·120 → 100 | 99는 반쯤 들킴, 100 이상은 첫 조사 전 들킴 |
| A02·A03 | 털과 열린 창문. 바람을 부정하고 목격을 말함 / 바람만 인정 | 25 → 25 | 둘 다 해피. 전자는 부정 해석 오류, 후자는 답변 소진 |
| A04–A06 | 소파 은닉과 청소 완료. 추측만 / 베란다 토분이 있다 / 없다 | 25 → 60 / 25 / 25 | 반쯤 들킴 / 해피 / 해피. 실제 토분은 있음 |
| A07 | A04에서 쓰레기 하나만 남김 | 27 → 100 | 청소기가 숨긴 조각 발견, 들킴 |
| A08 | 같은 색 화분과 몬스테라로 교체, 원본 조각은 바닥 | 25 → 25 | 청소기를 켜도 파편 질문 없이 해피 |
| A09·A10 | 교체 후 필레아를 다른 흙 화분에 심음. 빨래 수거를 말하지 않음 / 말함 | 25 → 65 / 25 | 베란다 방문으로 들킴 / 바구니 확인 후 해피 |
| A11 | A10에서 빨래 네 벌만 넣고 마지막 한 벌을 든 상태에 해당하는 값 | 28 → 28 | 바구니 확인만으로 해피 |
| A12·A13 | 빈 원본 화분을 깨끗하게 수리하고 흙만 버림. 빨래 질문에서 평범한 대답 / 파손 고백 | 23 → 23 | 둘 다 해피. 식물 질문도 고백 엔딩도 없음 |
| A14 | 같은 색 교체 화분에 식물 없음 | 25 → 30 | 다른 식물로 판정해 들킴 |
| A15·A16 | 본드 자국이 남은 수리. 추측만 / 베란다에 토분이 있다고 말함 | 23 → 30 / 23 | 반쯤 들킴 / 해피 |
| A17 | 깨끗하게 수리한 원본에 필레아를 심고 흙과 빨래 정리 후 수거를 알림 | 8 → 8 | 베란다와 식물 검사를 모두 피하고 해피 |
| **A18·A19** | **교체 후 필레아를 옮겨 심고, 빨래 5벌·흙·쓰레기 7개 정리 후 수거를 알림. 원본 파편은 바닥 / 소파** | **29 → 29 / 29 → 40** | **바닥이면 해피, 소파면 반쯤 들킴** |
| A20 | 원본 접착률 [70% 초과](../Assets/Scripts/PlanterPrototype/Repair/PlanterGlueMinigame.cs#L68), 몬스테라 복구, 집안일 생략 | 25 → 25 | 쓰레기로 청소기는 돌지만 화분 질문 없이 해피 |
| A21 | A19와 같은 상태에서 파편 질문에 파손 고백 | 29 → 100 | 일반 질문에서는 고백 엔딩. A13과 대조 |

Cat 사례는 하한만 바꿔 다른 조건을 통제했다. Cat-25와 A14처럼 점수를 따로 넣은 사례는 해당 점수를 얻는 집안일 과정을 생략했다. A11도 현재 저장되는 빨래 상태 두 값만 주입했다. 손에 든 마지막 옷까지 실제로 허용되는지는 아래 현장 검증 항목에 포함했다.

## 우선 수정할 판정 오류

### 1. 실제로 보이는 파편과 숨긴 파편을 구분하지 못한다

[귀가 상태 수집 34–72행](../Assets/Scripts/MomAI/HouseMomStateCapture.cs#L34)에서 원본 파손 여부로 `Broken`을 정하고 파편은 소파, 작업대, 바닥 순으로 한 곳만 저장한다. [거실 관찰](../Assets/Scripts/MomAI/MomHouseState.cs#L140)은 `Broken`이면 항상 파손을 보았다고 하고, `Replaced`이면 바닥 파편을 파손 단서로 읽지 않는다. [청소 판단](../Assets/Scripts/MomAI/MomConversation.cs#L562)은 같은 위치 값을 사용한다.

- **전부 숨김** — 탁자가 비고 파편이 보이지 않아도 “깨진 화분과 파편이 있다”는 관찰이 생긴다.
- **일부만 숨김** — 소파 1개와 바닥 8개가 소파 9개와 같은 값이 된다. 흙과 쓰레기를 없애면 남은 파편 때문에 청소기를 돌려야 하는 상황을 놓친다.
- **바꿔치기** — 바닥 9개를 그대로 둬도 청소기를 켠 뒤 파편을 문제 삼지 않고 끝날 수 있다(A08).
- **작업대** — [실제 조립 장소](../Assets/Scripts/Household/HouseRepair.cs#L81)는 거실 탁자다. [관찰 조건](../Assets/Scripts/MomAI/MomHouseState.cs#L91)과 [AI에 주는 설명](../Assets/Scripts/MomAI/MomAIProtocol.cs#L108)은 아이 방 책상과 방문 상태에 연결돼 있다.

**수정 기준** — 탁자 상태와 별도로 거실 노출, 소파 밑, 탁자 위, 손, 다른 방의 파편 수를 기록한다. 보이는 파편이 없다면 일단 빈자리만 관찰한다. 실물 파편 발견 시 기존 분실 의문을 갱신하고 은닉 의문은 실제로 찾아낸 뒤에만 연다.

### 2. 수리 여부에 따라 식물 검사가 달라진다

[수리 완료](../Assets/Scripts/Household/HousePlanters.cs#L298)는 도자기와 흙만 복구한다. [다시 심기](../Assets/Scripts/Household/HousePlanters.cs#L409)는 별도 행동이다. [관찰 분기](../Assets/Scripts/MomAI/MomHouseState.cs#L151)는 수리 화분에서 본드만, 교체 화분에서 색과 식물을 검사한다. 빈 교체 화분에도 “다른 식물이 심겨 있다”는 설명을 준다.

**수정 기준** — 기존 [InspectTable](../Assets/Scripts/Household/HousePlanters.cs#L82)과 실제 식물 종류를 공통으로 사용해 식물 없음, 몬스테라, 필레아를 구분한다. 동일한 외관이면 원본과 교체품의 식물 관찰이 일치해야 한다. 손에 든 몬스테라도 바닥에 있다고 단정하지 않는다.

### 3. 상관없는 사실이나 부정문으로 의문을 풀 수 있다

[주장 처리](../Assets/Scripts/MomAI/MomConversation.cs#L251)에서 [IsAsserted](../Assets/Scripts/MomAI/MomAITypes.cs#L98)는 ‘그렇다’와 ‘아니다’를 모두 포함한다. [확인 결과](../Assets/Scripts/MomAI/MomConversation.cs#L690)는 실제 물건이 있는지만 보고 현재 질문의 의문을 닫는다. A05와 A06은 정반대 답변인데 결과가 같다. A16에서는 토분이 베란다에 있다는 사실로 본드 자국까지 해명된다.

**수정 기준** — 계기 주장은 긍정일 때만 인정한다. 위치를 검증할 때는 주어·장소·시점·긍정 여부를 대조하고, 그 사실이 직접 설명할 수 있는 의문만 해소한다. 이미 봤던 장소를 기억으로 확인할 때도 같은 규칙을 적용한다.

### 4. 빨래 질문에서 고백과 수량이 누락된다

[대답 분기](../Assets/Scripts/MomAI/MomConversation.cs#L142)가 일반 고백 판정보다 먼저 반환한다. A13에서 “내가 깼어”에 해당하는 확정 주장을 줘도 해피로 끝났다. 또 [옷을 집으면](../Assets/Scripts/Household/HouseInteractionController.cs#L332) 빨랫대에서 즉시 빠지고 [상태 수집](../Assets/Scripts/MomAI/HouseMomStateCapture.cs#L73)은 바구니에 한 벌 이상 있는지만 기록한다. [빨래 확인](../Assets/Scripts/MomAI/MomConversation.cs#L593)은 남은 옷이 없으면 바구니를 다 채웠다고 본다.

**수정 기준** — 고백은 빨래 응답에도 적용하고 빨래 답변을 무료로 처리하는 규칙은 유지한다. 바구니의 실제 의류 ID와 처음 널린 의류를 대조한다. ‘4벌 수납 + 1벌 손’과 ‘5벌 수납’에서 엄마의 방문이 달라야 한다.

## 밸런스와 기획 결정

### 귀가 점수를 언제까지 유지할 것인가

[파손과 수리](../Assets/Scripts/PlanterPrototype/BreakablePlanter.cs#L220), [정리 보상](../Assets/Scripts/Household/ItemReceiver.cs#L106), [귀가 시 동결](../Assets/Scripts/MomAI/HouseMomSequence.cs#L192)을 거쳐 [총점](../Assets/Scripts/MomAI/MomSuspicion.cs#L106)을 계산한다. [통합 문서](MomHomecoming.md#의심도-연결)는 파손 이중 계산을 막으려고 하한을 두었다고 명시한다. [초기 기획](../jam/MOM_AI.md#고양이-탓으로-돌리기)의 45 → 25 → 0은 파손 의문 자체에는 적용되지만 화면의 총점은 다르다.

> 일반 총점 = 귀가 점수와 미해결 의문 합계 중 큰 값 + 모순·회피·태도 벌점. 현재 상한은 100점이다.

[씬 설정](../Assets/Scenes/House.unity#L5542)은 질문 기준 20, 반쯤 들킴 30, 즉시 들킴 100이다. [종료 규칙](../Assets/Scripts/MomAI/MomConversation.cs#L434)에 따라 식물 의문, 미해결 의문에 연결된 모순, 회피·무례 누적 등은 점수보다 우선할 수 있다.

- 수리 없이 60에서 시작하면 해피에 필요한 최소 감점은 31점이다. 정리 9개와 빨래 5벌의 보상 합계는 33점이다. 흙 한 묶음까지 더하면 총 35점이다.
- 수리 성공은 즉시 35점을 낮춘다. 눈에 띄는 본드가 남으면 30점 의문이 생겨 추가 정리만으로는 해피에 도달하지 못한다.
- 두 번 파손되고 수리·정리 감점이 없으면 120점이 되어 [첫 조사 전 종료](../Assets/Scripts/MomAI/MomConversation.cs#L452)한다. 한 번 수리한 뒤 다시 깨진 경우에는 60−35+60 = 85점이다. 두 상황을 구분해야 한다.

**권장 방향** — 고양이 설명과 바꿔치기도 독립적인 해피 공략으로 인정하려면 귀가 점수는 첫 말투에 반영하고, 확인을 마친 파손은 해당 의문의 현재 점수로 대체한다. 정리의 이점은 청소기·베란다 방문 회피와 남은 흔적에서 유지한다. 집안일이 공통 필수 조건이라면 현재 하한을 유지하되 해소된 의문과 남은 점수의 이유를 따로 보여 준다. 아울러 목격 단계까지 끝내야 해피인지 A03을 기준으로 결정한다.

### 준비 수단과 대화 서비스의 차이

| 항목 | 현 상태와 근거 | 제안 |
|---|---|---|
| 로봇청소기 | [씬에서 구동 비활성](../Assets/Scenes/House.unity#L2381). [출발점에서 20cm 초과 이동](../Assets/Scripts/MomAI/HouseMomSequence.cs#L130)을 작동으로 기록한다. 플레이어 조작은 찾지 못했고 [엄마가 켜는 시점](../Assets/Scripts/MomAI/MomActionDirector.cs#L378)은 귀가 상태 동결 후다. | 플레이어가 켤 수 있게 할 경우 실제 가동 이벤트를 저장한다. 충전 위치와 사용 이력을 독립적으로 검사한다. |
| 장난감·도색 | [상태 수집](../Assets/Scripts/MomAI/HouseMomStateCapture.cs#L51)에서 장난감은 항상 Elsewhere다. [색상](../Assets/Scripts/MomAI/HouseMomStateCapture.cs#L84)은 도자기 종류만 보고 Perfect 또는 Unpainted다. | 연동 전에는 해당 공략을 안내하지 않는다. 같은 색 화분을 가져온 것만으로 고백 대사에 ‘색칠하고’가 붙는 [문제](../Assets/Scripts/MomAI/MomConversation.cs#L822)도 분리한다. |
| API 장애 | [초기 설계](../jam/MOM_AI_DATA.md#L306)는 선택지 전환을 명시한다. [실제 대화](../Assets/Scripts/MomAI/MomCinematicDialogueView.cs#L343)는 판독 실패 시 횟수를 쓰지 않고 재전송한다. 오프라인 선택지 처리는 에디터 미리보기 전용이다. | 장기 장애 시 선택지로 완주할 수 있게 할지 결정한다. 답변 판독 실패와 대사 다듬기 실패를 구분해 검증한다. |
| 고백·태도 | [고백](../Assets/Scripts/MomAI/MomConversation.cs#L384)은 파손·은닉 두 주장만 직접 받는다. [기획](../jam/MOM_AI.md#L197)은 원인에 해당하는 도색·접착·이동도 포함한다. [욕설](../Assets/Scripts/MomAI/MomConversation.cs#L121)은 설정의 +20과 달리 즉시 들킴이다. | 고백 범위와 욕설 즉시 종료가 최신 의도인지 확정하고 예시와 씬 설정을 맞춘다. |

## 수정 후 확인할 항목

- [ ] 거실·소파 파편을 9/0, 8/1, 0/9로 바꾸고 각각 탁자를 비우거나 같은 색 화분으로 교체한다. 실제 보이는 파편과 엄마 대사, 청소기 작동, 소파 발견 여부를 비교한다.
- [ ] 원본 수리와 교체 각각에 식물 없음·몬스테라·필레아를 조합한다. 빈 화분과 다른 종을 대사에서도 구분한다.
- [ ] 창문을 닫아 둠·열어 둠·열었다 닫음으로 바꾸고 털 유무와 계기 긍정·부정을 교차한다. 서늘한 방에서 “내가 닫았어”를 설명으로 인정하는 경로를 보존한다.
- [ ] 마지막 옷을 손에 든 채 00:00을 맞고, 전부 수납한 경우와 비교한다. 일반 질문과 빨래 질문에 같은 파손 고백을 입력한다.
- [ ] 29/30, 99/100 경계에서 파손을 해명한 전후의 말투·막대·엔딩을 함께 본다. 의문과 무관한 위치 주장은 관찰만 추가해야 한다.
- [ ] 같은 물건을 두 번 정리해도 보상은 한 번만 주고, 귀가 후 물리 이벤트로 점수가 바뀌지 않아야 한다. 방문 전에는 숨긴 단서가 대화에 노출되지 않아야 한다.
- [ ] 빌드에서 API 키 확인 실패, 판독 실패, 대사 재작성 실패를 각각 재현한다. 재시도해도 답변 횟수가 중복 차감되지 않는지 확인한다.

## 부록 · 판정 재현 방법

<details>
<summary>PowerShell 7에서 28개 고정 사례 실행하기</summary>

새 PowerShell 세션에서 작업 폴더를 `Game`으로 두고 아래 블록을 실행한다. Unity 프로젝트 파일에 쓰지 않는다. 각 줄은 사례 ID, 귀가 점수, 엔딩과 총점, 방문·질문 순서다. 질문 뒤 괄호 안은 그때의 총점이다. 이 코드는 당시 현상을 재현하는 용도이며 현재의 잘못된 동작을 정답으로 고정하지 않는다.

```powershell
$ErrorActionPreference = 'Stop'
$names = 'MomAITypes','MomHouseState','MomChoiceBook','MomSuspicion','MomConversation','MomAIProtocol'
Add-Type -Path ($names | ForEach-Object { (Resolve-Path "Assets/Scripts/MomAI/$_.cs").Path })
$wind = [MomsComing.MomAI.Claim]::new('cat','ReactedTo','wind','AtBreak')
$noWind = [MomsComing.MomAI.Claim]::new('cat','ReactedTo','wind','AtBreak','No','Asserted')
$saw = [MomsComing.MomAI.Claim]::new('cat','Near','living_room_table_pot','AfterBreak')
$pot = [MomsComing.MomAI.Claim]::new('veranda_pot_clay','IsAt','veranda','Now')
$noPot = [MomsComing.MomAI.Claim]::new('veranda_pot_clay','IsAt','veranda','Now','No','Asserted')
$admit = [MomsComing.MomAI.Claim]::new('player','Caused','break','AtBreak')
$took = [MomsComing.MomAI.Claim]::new('player','Did','take_laundry','WhileMomOut')
$guess = [MomsComing.MomAI.Claim]::new('cat','Caused','break','AtBreak','Yes','Guess')
function Test-MomRound($id, $house, $initial, $claims=@(), $laundry=$null) {
    $c = [MomsComing.MomAI.MomConversation]::new($house,$null)
    $c.WaitForVisits = $true
    $c.Suspicion.SetInitialSuspicion($initial)
    $c.Start()
    $steps = @()
    $i = 0
    while ($c.Ending -eq 'None') {
        if ($steps.Count -gt 35) { throw "No ending in $id" }
        if ($c.IsWaitingForVisit) {
            $steps += [string]$c.PendingVisit
            $null = $c.Arrived()
            continue
        }
        $q = $c.Current.Key
        $steps += "$q($($c.Total))"
        $a = [MomsComing.MomAI.Answer]::new('test')
        if ($q -eq 'routine_laundry') {
            if ($laundry) { $a.Claims.Add($laundry) }
        } elseif ($i -lt $claims.Count) { $a.Claims.Add($claims[$i++]) }
        else { $a.Claims.Add($guess) }
        $c.Answer($a)
    }
    "$id $initial -> $($c.Ending) $($c.Total) | $steps"
}
$b = [MomsComing.MomAI.MomHouseState]::new()
$b.toy = 'Elsewhere'
$b.looseTrash = 9
Test-MomRound A01 $b 60
$b.furAtPot = $b.windowOpen = $true
foreach ($n in 60,30,29,25,99,100,120) { Test-MomRound "Cat-$n" $b $n @($wind,$saw) }
$b.soilOnFloor = $b.laundryHanging = $false
$b.laundryInBasket = $true
$b.laundryExpected = $b.laundryStored = 5
$b.looseTrash = 0
$b.shards = 'Sofa'
Test-MomRound A02 $b 25 @($noWind,$saw) $took
Test-MomRound A03 $b 25 @($wind) $took
$b.furAtPot = $b.windowOpen = $false
Test-MomRound A04 $b 25 @() $took
Test-MomRound A05 $b 25 @($pot)
Test-MomRound A06 $b 25 @($noPot)
$b.looseTrash = 1
Test-MomRound A07 $b 27 @() $took
$b.looseTrash = 0
$b.pot = 'Replaced'
$b.paint = 'Perfect'
$b.monstera = 'InLivingRoomPot'
$b.shards = 'Floor'
Test-MomRound A08 $b 25 @() $took
$b.shards = 'Sofa'
$b.pilea = 'SoilPot'
$b.clayPotOnShelf = $false
Test-MomRound A09 $b 25
Test-MomRound A10 $b 25 @() $took
$b.laundryStored = 4
Test-MomRound A11 $b 28 @() $took
$b.laundryStored = 5
$r = [MomsComing.MomAI.MomHouseState]::new()
$r.toy = 'Elsewhere'
$r.soilOnFloor = $r.plantIsMonstera = $false
$r.emptyPot = $true
$r.pot = 'Repaired'
$r.shards = 'None'
Test-MomRound A12 $r 23
Test-MomRound A13 $r 23 @() $admit
$r.shards = 'Floor'
$r.pot = 'Replaced'
$r.paint = 'Perfect'
Test-MomRound A14 $r 25
$r.pot = 'Repaired'
$r.shards = 'None'
$r.paint = 'NotNeeded'
$r.emptyPot = $false
$r.plantIsMonstera = $true
$r.monstera = 'InLivingRoomPot'
$r.glue = 'Lots'
Test-MomRound A15 $r 23
Test-MomRound A16 $r 23 @($pot)
$r.glue = 'None'
$r.laundryHanging = $r.clayPotOnShelf = $false
$r.laundryInBasket = $true
$r.laundryExpected = $r.laundryStored = 5
$r.plantIsMonstera = $false
$r.monstera = 'Floor'
$r.pilea = 'LivingRoomPot'
Test-MomRound A17 $r 8 @() $took
$b.looseTrash = 2
$b.shards = 'Floor'
Test-MomRound A18 $b 29 @() $took
$b.shards = 'Sofa'
Test-MomRound A19 $b 29 @() $took
$clean = [MomsComing.MomAI.MomHouseState]::new()
$clean.toy = 'Elsewhere'
$clean.pot = 'Repaired'
$clean.shards = 'None'
$clean.monstera = 'InLivingRoomPot'
$clean.soilOnFloor = $false
$clean.looseTrash = 9
Test-MomRound A20 $clean 25
Test-MomRound A21 $b 29 @($admit)
```

</details>

## 추가 수정안 · 흙을 쓸고 버리는 선택에 대한 엄마 AI의 대응

기준은 흙 청소가 통합된 `20cd3c0`이다. 아래 **현재 결과**는 판정 코드에서 확인했고 **수정안**은 구현 전 작성한 기준이다.

**흙을 쓸면 바닥 흔적이 사라지고, 쓰레기통에 비우면 정리 보상을 받는 두 단계는 유지한다.** 엄마는 거실에 도착했을 때 바닥을 보고 청소 여부를 정한다. 아이가 어디까지 치웠다고 말하면 그때 확인한 증거에 맞춰 반응한다. 바닥이 깨끗하다는 사실만으로 누가 쓸었는지, 어디에 버렸는지까지 알 수는 없다.

### 현재 결과 · 흙을 치우면 무엇이 달라지는가

A10처럼 같은 색 화분에 몬스테라를 심고 필레아를 다른 화분으로 옮겼다. 원본 파편은 소파 밑에 전부 숨기고, 쓰레기 9개와 빨래 5벌을 정리한 뒤 엄마에게 빨래를 걷었다고 답했다. 다른 질문에는 부록과 같은 추측을 반복했다. 이 조건에서 흙을 처리하기 전 귀가 점수는 60−18−15 = 27점이다.

| 사례 | 00:00에 남은 상태 | 현재 엄마의 행동 | 귀가 → 최종 |
|---|---|---|---|
| S1 | 흙을 바닥에 둠 | 흙을 묻고 청소기를 돌려 숨긴 파편을 발견 | 27 → 60, 반쯤 들킴 |
| S2 | 흙을 쓰레받이에 담기만 함 | 바닥이 깨끗해 청소를 건너뜀 | 27 → 27, 해피 |
| S3 | 흙을 쓰레기통에 비움 | 청소를 건너뛰고 이미 받은 정리 보상을 유지 | 25 → 25, 해피 |
| S4 | S3에서 일반 쓰레기 한 개를 남김 | 쓰레기 때문에 청소기를 돌려 파편 발견 | 27 → 40, 반쯤 들킴 |
| S5 | S3에서 파편을 전부 거실 바닥에 둠 | 청소기를 돌리지만 보이는 파편을 추궁하지 않음 | 25 → 25, 해피 |

S1의 60점은 흙 의문 20점과 은닉 의문 40점의 합이다. 흙을 쓸어 얻는 가장 큰 이점은 **청소기가 소파 밑을 뒤질 이유를 없애는 것**이다. S4처럼 쓰레기가 남으면 이 이점은 사라진다. S5는 앞서 지적한 파편 관찰 오류이므로 흙 청소 보상과 별도로 수정한다.

[기존 상호작용 검사](../Assets/Editor/HouseMomSequenceValidation.cs#L716)는 담기와 폐기의 시점 차이를 검증한다. 위 다섯 건은 부록의 `Test-MomRound`에 해당 상태와 점수를 직접 넣어 재현했다. 현행 판정은 S2와 S3 모두 `soilOnFloor = false`로 받는다. 따라서 점수가 같으면 두 상태를 대화로 구별하지 못한다.

### 제안 1 · 엄마가 볼 수 있는 흙만 기록한다

- **바닥** — [귀가 상태 수집](../Assets/Scripts/MomAI/HouseMomStateCapture.cs#L60)은 모든 화분의 흙더미와 쏟아지는 상태를 한 값으로 합친다. 거실과 베란다를 구분하고 실제 흙이 떨어진 위치를 기준으로 기록한다. 베란다에만 흙이 있으면 베란다에 갔을 때 발견한다. 식물이 바닥에 있다는 이유만으로 흙 관찰을 추가하지 않는다.
- **쓰레받이와 쓰레기통** — 귀가 시 각 용기에 담긴 흙 묶음 수를 별도로 고정한다. [용기 안의 항목 ID](../Assets/Scripts/Household/ItemReceiver.cs#L25)로 [등록된 물건](../Assets/Scripts/Household/HouseholdItems.cs#L41)을 찾아 `Shape.Soil`만 센다. 일반 쓰레기나 한 화분에서 생긴 여러 흙더미를 중복 집계하지 않는다. 여러 화분이 깨지면 바닥과 양쪽 용기에 동시에 흙이 있을 수 있다.
- **수리** — [수리 완료 시 바닥 흙을 지우는 처리](../Assets/Scripts/PlanterPrototype/BreakablePlanter.cs#L332)는 유지한다. 자동으로 사라진 흙은 직접 청소한 증거가 아니다. 이때 ‘잘 쓸었네’라는 칭찬이나 폐기 보상을 만들지 않는다.
- **관찰 시점** — 용기 내용은 내부 판정용으로만 보관한다. 엄마가 실제로 보거나 확인하기 전에는 대화 모델에 보내지 않는다. [쓰레기통을 항상 이상 없음으로 처리하는 분기](../Assets/Scripts/MomAI/MomHouseState.cs#L120)에서 ‘화분 조각이 없다’와 ‘흙이 있다’를 독립적으로 판정한다.

### 제안 2 · 청소 행동과 파손 원인을 따로 묻는다

[대화 단어장](../Assets/Scripts/MomAI/MomAIProtocol.cs#L55)에 이미 있는 `sweep`을 쓸기 주장으로 사용한다. 흙을 쓰레기통에 비웠다는 완료 주장은 따로 구분한다. [대답 판정](../Assets/Scripts/MomAI/MomConversation.cs#L227)에서는 대상·시점·긍정 여부를 함께 검사한다.

| 아이의 말과 확인된 단서 | 엄마의 대사 예시 | 판정 제안 |
|---|---|---|
| “흙은 쓸어 놨어.” 거실 바닥이 깨끗함 | “바닥은 깨끗하네. 그런데 화분은 어디 갔어?” | 화분이 실제로 없을 때만 이어서 묻는다. 청소 설명으로 파손·분실·은닉 의문을 닫지 않는다. |
| “일단 쓸어 담았어.” 쓰레받이에 흙이 보임 | “담아 뒀구나. 이따 비워 줘.” | 수거만 인정한다. 벌점과 폐기 보상은 없다. |
| “흙은 쓰레기통에 버렸어.” 확인한 통에 흙이 있음 | “여기 있네. 치워 줘서 고마워.” | 폐기 설명만 인정한다. 이미 반영한 2점을 다시 빼지 않는다. |
| “거실 바닥에 흙이 하나도 없어.” 지금 거실에 흙이 보임 | “그럼 탁자 밑에 보이는 건 뭐야?” | 같은 장소와 현재 상태에 관한 명백한 모순만 기존 규칙으로 한 번 처리한다. |
| “아까 한 번 쓸었어.” 지금 흙이 남아 있음 | “또 쏟아진 거야? 여기 조금 남았네.” | 일부 수거 또는 재파손 가능성이 있어 바로 거짓말로 판정하지 않는다. |

쓰레기통 확인은 아이가 장소를 명시했고 확인이 필요할 때 기존 추가 방문 예산 안에서만 한다. 확인하지 못하면 미확인으로 둔다. 단순히 “쓸었어”라고 했을 때마다 쓰레기통으로 이동하지 않는다.

### 제안 3 · 점수와 청소기 작동 조건을 분리한다

1. [정리 보상](../Assets/Scripts/Household/ItemReceiver.cs#L106)은 쓰레기통에 들어간 흙 한 묶음당 −2점, 고유 ID당 한 번으로 유지한다. 쓰레받이 반납, 엄마의 확인, 같은 답변 반복으로 추가 감점하지 않는다.
2. [흙 의문 20점](../Assets/Scripts/MomAI/MomSuspicion.cs#L233)은 다른 파손·분실 근거가 없는 경우에만 적용한다. 같은 사고로 이미 파손 60점이 열려 있으면 흙 20점을 더하지 않는다. 흙을 치워도 본드, 식물, 파편, 고양이 털은 각자 관찰한다.
3. [거실 청소기](../Assets/Scripts/MomAI/MomConversation.cs#L562)는 거실에 노출된 흙·일반 쓰레기·바닥 파편 중 하나라도 있을 때만 켠다. 쓰레받이 안의 흙이나 소파 밑에 숨긴 조각 자체는 작동 조건에서 제외한다. 소파와 바닥에 파편이 나뉘어 있으면 둘 다 기록하고, 이미 찾은 은닉 증거는 다시 가산하지 않는다.

### 추가 검수 항목

- [ ] S1–S4의 청소기 작동 차이를 유지한다. S5에서는 교체 화분 앞에 남은 파편을 먼저 지적한다.
- [ ] 흙을 담은 직후, 쓰레받이를 반납한 직후, 통에 비운 직후 각각 시간을 종료한다. 앞 두 경우는 보상 없이 바닥만 깨끗하고, 마지막 경우에만 묶음당 2점이 빠진다.
- [ ] 흙이 쏟아지는 도중과 수거 직후에 각각 00:00을 맞는다. 귀가 후 물리 변화로 엄마의 관찰과 점수가 서로 달라지지 않는다.
- [ ] 베란다에만 흙이 남은 경우, 두 화분 중 하나의 흙만 치운 경우, 수리로 흙이 사라진 경우를 구분한다. 직접 확인하지 않은 용기 내용은 엄마 대사에 나오지 않는다.
- [ ] “아까 쓸었어”, “지금 하나도 없어”, “버리지는 않았어”를 같은 현장에 입력한다. 과거 행동·현재 상태·부정문을 구분하고 청소 설명으로 다른 의문을 해소하지 않는다.
