# 엄마 행동 구현 준비서 — 말만 하는 엄마를 움직이는 엄마로

구현 전 준비 문서 · 2026-12-22 · 규칙은 [엄마 AI 설계안](MOM_AI.md), 값은 [데이터 정의](MOM_AI_DATA.md), 집 기능은 [기능 명세](SPEC.md)와 [수납 API](HOUSEHOLD_RECEIVERS.md)를 따른다. 이 문서는 **판정 규칙을 바꾸지 않고**, 판정 코드가 이미 결정하는 확인·루틴을 화면에서 실제 행동으로 보이게 하는 데 필요한 것을 정리한다.

대조한 문서: `jam/MOM_AI.md`, `jam/MOM_AI_DATA.md`, `jam/SPEC.md`, `jam/HOUSEHOLD_RECEIVERS.md`, `Docs/MomHomecoming.md`, `Assets/PlanterPrototype/README.md`, `Assets/Environment/Art/Furnishings/Planters/README.md`.

## 1. 현재 상태 진단

### 판정 쪽은 이미 행동을 "결정"하고 있다

`MomConversation`은 엄마가 어디에 가서 무엇을 볼지 이미 정한다. 빠진 것은 **실행**이다.

| 판정 코드가 결정하는 것 | 위치 | 지금 화면에서 일어나는 일 |
| --- | --- | --- |
| 루틴: 현관 훑어보기 → 거실 화분 가까이 보기 → (빨래가 널려 있으면) 빨래 걷기 | `MomConversation.RunRoutine` | 지문 한 줄 "(엄마가 거실 화분을 가까이 본다)", "비 오기 전에 빨래부터 걷어야겠다." 뒤 결과가 즉시 반영된다. 엄마는 현관에 서 있다. |
| 대답에 따른 확인 방문: 화분 뒷면, 청소기, 베란다, 소파 밑, 쓰레기통 | `PlanVisit` → `checks` → `RunCheck` / `Inspect` | 지문 "(엄마가 베란다로 간다)" 뒤 즉시 결과. 이동·애니메이션 없음. |
| 이미 본 곳은 기억으로 대조 | `Check.FromMemory` | 문제없음 (이동이 필요 없는 행동) |
| 비상금 발견 → 아빠에게 전화하러 감 | `MoneyFound` | 대사만 있음 |

### 실행 쪽은 반쯤 만들어져 있고 연결이 끊겨 있다

| 준비물 | 상태 | 문제 |
| --- | --- | --- |
| `MomConversation.WaitForVisits` / `PendingVisit` / `Arrived()` | 구현됨 | 메인 흐름에서 꺼져 있다. `HouseMomSequence.StartArrival`이 `dialogue.Configure(snapshot, FinalSuspicion)`을 walker 없이 호출 → `WaitForVisits = false`. |
| `MomCinematicDialogueView`의 걷기 대기 루프 | 구현됨 (`Update`에서 `walker.GoTo` → `Arrived` → `RewriteAndPresent`) | walker가 null이라 실행되지 않는다. |
| `MomWalker` | 구현됨 | 엄마 프리팹에 안 붙어 있다. Animator에 `Speed` float을 넣는 방식인데 `Mom_Expressions.controller`에는 파라미터가 없다 → 걷는 동안 정지 포즈로 미끄러진다. |
| `MomInspectionPoint` | 구현됨 | **어느 씬에도 0개.** 없으면 경고만 남기고 즉시 도착 처리된다. |
| NavMesh | 없음 | `com.unity.ai.navigation` 패키지 미설치. 지금이면 벽을 뚫고 직선 이동한다. |
| 애니메이션 | `Walk`, `JogForward`, `AngryPoint`, `Threatening`, `PointCustom`, `Sitting` | Idle, 숙여 보기, 쪼그려 앉기, 집어 들기, 팔 뻗어 걷기, 전화 동작이 없다. Idle이 없어 제스처 마지막 포즈로 멈춰 있다. |
| 카메라 | 현관 앞 고정 카메라(`StartArrival`) | 엄마가 베란다·소파로 가면 화면 밖으로 사라진다. |
| 월드 변화 | 없음 | 빨래를 걷어도 옷이 그대로, 화분 뒷면을 봐도 화분이 안 돌아간다. 소파 밑 조각을 찾아도 그대로 숨겨져 있다. |
| 질문할 때 단서 바라보기 | 설계에만 있음 (MOM_AI.md 질문 단계: "질문한 단서 쪽을 바라보게") | 미구현 |

## 2. 기획 문서와 코드의 차이

행동을 붙이기 전에 알아야 할 불일치다. 행동만 붙이면 "가서 봤는데 아무것도 없음"이 되거나 기획과 다른 것을 보게 된다.

### 2-1. 엄마 행동 어휘

데이터 정의의 [엄마 행동과 장소](MOM_AI_DATA.md#엄마-행동과-장소)는 행동을 `MoveTo`, `Inspect`, `Search`, `Interact`, `Ask`, `ResumeRoutine` 여섯 개로 정했다. 실행 레이어도 **이 이름을 그대로 쓴다** (아래 3장의 `MomActionKind`). 빨래 걷기는 기획상 루틴 집안일이므로 `ResumeRoutine`의 한 단계로 본다.

| 기획 행동 | 대상 (데이터 정의) | 코드에서 대응하는 것 | 차이 |
| --- | --- | --- | --- |
| `MoveTo` | `living_room`, `veranda`, `sofa`, `trash_can`, `kitchen` | `Place` 열거형 | `kitchen` 없음 (쓰레기통이 부엌 입구에 있으므로 `TrashCan` 지점으로 대신 가능) |
| `Inspect` | 화분 앞면, 화분 뒷면, `cat` | `LivingRoom`, `PotBack` | **고양이 Inspect 없음** (`obs_cat_at`) |
| `Search` | `sofa`, `trash_can` | `Sofa`, `TrashCan` | 일치 |
| `Interact` | (스티커 추가 시) | 없음 | 콘텐츠 추가 시 |
| `Ask` | 열린 의문 | `PickQuestion` | 일치 |
| `ResumeRoutine` | — | `routine` 큐 | 일치 |

### 2-2. 관찰 목록

| 데이터 정의 관찰 | 코드 `Obs` | 메모 |
| --- | --- | --- |
| `obs_pot_ok` | 없음 | 관찰 없음으로 대신하고 있다. 연출(화분 보고 고개 끄덕이기)에는 필요 |
| `obs_cat_at` | 없음 | 고양이 위치 주장(`cat is_at`) 확인용. 미구현 |
| `obs_stucky_hidden` | `StuckyFound` | 장소 정보 없음. 들고 오는 연출에 장소별 처리 필요 |
| `obs_shards_sofa` / `obs_shards_trash` | `ShardsFound` 하나 | 장소는 `Check.Place`로 알 수 있으니 문제없음 |
| `obs_laundry_hanging` | `MomHouseState.laundryHanging` | 관찰이 아니라 기억으로 처리 — 기획과 일치 |
| 나머지 | 일치 | |

### 2-3. 집 모델과 귀가 스냅샷

2026-12-22에 기획을 실제 씬에 맞췄다 ([데이터 정의 사물 목록](MOM_AI_DATA.md#사물-목록)). 화분 3종(테라코타 `Clay`, 청록 `Fluted`, 아이보리 `Porcelain`), 식물 2종(몬스테라 `Broadleaf`, 필레아 `Pilea`), 베란다 6자리 무작위 배치, 모든 화분에 흙이 있음. 스투키·다육이·사각/길쭉 화분은 기획에서 뺐다.

**코드는 아직 옛 이름이다.** `MomAI` 폴더 6개 파일에 `Stucky`, `TallPot`, `SquareSoilGone`과 엄마 대사 "스투키"가 남아 있다 (7장 참고).

`HouseMomStateCapture`가 채워야 할 것:

| 필드 | 현재 캡처 | 기획 개념 | 필요한 결정 / 작업 |
| --- | --- | --- | --- |
| `roundPotOnShelf` | 필레아 테라코타 화분(`OriginalBalconyRoundPot`)만 본다 | 베란다 빈자리 (`obs_veranda_empty`) | 여섯 자리 중 어디든 비면 빈자리로 볼지 결정 (7장) |
| `squareSoilUsed` | 기본값 `false` 고정 | (삭제) | 흙을 빼는 기능이 없으므로 필드와 `Obs.SquareSoilGone` 제거 |
| `stucky` | 기본값 `InRoundPot` 고정 | 필레아 위치 | 필레아 위치로 계산: 원래 화분 / 흙 화분에 옮겨 심음 / 플레이어 손. 뽑은 식물은 내려놓을 수 없어 소파·쓰레기통·아이 방은 지금 나올 수 없다 |
| `stucky == TallPot` | 계산 안 함 | 흙 화분에 필레아가 심김 (`obs_soil_pot_planted`) | 베란다 흙 화분 중 하나에 필레아가 있으면 참 |
| `money` | 기본값 `Hidden` 고정 | 비상금 봉투 | **비상금 오브젝트가 씬에 없다.** 오브젝트 추가 + 위치 결정 필요 (추천: 흙 화분 하나 밑) |
| `toy` | 항상 `Elsewhere` | 장난감 바구니 / 화분 근처 | 고양이 장난감 오브젝트 위치로 판정 (장난감 계기 루트) |
| `shards` | Sofa / Workbench / Floor만 | + 쓰레기통 | 쓰레기통 `ItemReceiver`는 거실 쓰레기 9종만 받는다. **화분 조각을 쓰레기통에 버리는 기능 자체가 없다** → 기능 추가 여부 결정 |
| `paint` | `Perfect` / `Unpainted`만 | 얼룩 많음 / 앞면만 / 앞뒤 깔끔 / 안 함 ([보이는 단계](MOM_AI_DATA.md#보이는-단계)) | `PlanterPaintCoverage`로 앞·뒷면 커버리지를 나눠 계산. 화분 뒷면 확인(A6)이 의미를 가지려면 필수 |
| `glue` | 접착 결과 Clean → Little, 그 외 → Lots | 깔끔히 닦음 / 조금 / 많이 | SPEC: 70% 초과 깨끗, 30~70% 자국. **"깔끔히 닦음(None)"이 나올 길이 없다** — Clean을 None으로 볼지 결정 |
| 플레이어가 들고 있던 조각 | 처리 없음 | "손에 든 조각은 사라지지 않는다" | 엄마에게 보이는지 결정 (지금은 렌더러만 숨김) |

## 3. 필요한 행동 목록

모든 행동은 같은 틀을 쓴다: **이동(`MoveTo`) → 도착 후 바라보기 → 수행 동작 → (월드 변화) → 판정 반영(`Arrived`) → 대사 → 플레이어 앞으로 복귀**.

| ID | 행동 | 기획 행동 | 발생 조건 (코드) | 서는 곳 / 바라볼 곳 | 수행 동작 | 월드 변화 | 우선순위 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| A1 | 현관에서 멀리 보기 | `Inspect`(먼 거리) | 루틴 `Entrance` | 현관 안쪽 / 거실 탁자 | 고개를 돌려 거실 쪽을 본다 (1~1.5초) | 없음 | P1 |
| A2 | 거실 화분 앞면 가까이 보기 | `MoveTo living_room_table` + `Inspect` | 루틴 `LivingRoom` | 원형 탁자 화분 앞 / 화분 | 허리 숙여 보기 | 없음 | **P0** |
| A3 | 지나가며 아이 방 책상 보기 | (루틴 2단계 부수) | `LivingRoom` 중 `playerRoomDoorOpen` | 아이 방 문 앞 / 책상 | 문간에서 고개 돌리기. **방에는 들어가지 않는다** | 없음 | P2 (지금은 A2에 포함) |
| A4 | 빨래 걷기 | `ResumeRoutine` | 루틴 `Laundry`, 또는 베란다 방문 중 "간 김에" | 베란다 건조대 → **거실 빨래통** | 건조대에서 팔 뻗어 걷기 → 거실 빨래통에 넣기 | 건조대 옷(최대 5벌)을 비우고 `LaundryBasket`의 `ItemReceiver.TryReceive(id)`로 접힌 빨래 표시 | **P0** |
| A5 | 베란다 둘러보기 | `MoveTo veranda` + 관찰 | 확인 `Veranda` (A4와 같은 지점) | 베란다 / 화분 선반 6자리 | 선반 쪽 보기 | 없음 | **P0** |
| A6 | 화분 뒷면 보기 | `Inspect living_room_table_pot_back` | 확인 `PotBack` | A2와 같은 지점 | 화분 들어 돌리기 | 화분 Y축 180° 회전 → 원위치 | P1 |
| A7 | 청소기 기록 확인 | `MoveTo` + `Inspect` | 확인 `Vacuum` | 청소기 **현재 위치** 옆 / 청소기 | 쪼그려 앉아 보기 (또는 휴대폰 앱 보기) | 없음 | P1 |
| A8 | 소파 밑 수색 | `Search sofa` | 확인 `Sofa` | 소파 앞 바닥 틈 / 소파 밑 | 무릎 꿇고 숙이기 | 조각이나 필레아를 찾으면 하나를 꺼내 손에 듦 (`underSofa.GetStoredShards()`) | P1 |
| A9 | 쓰레기통 수색 | `Search trash_can` | 확인 `TrashCan` | 부엌 입구 쓰레기통 앞 | 숙여서 뒤적이기 | 찾으면 꺼내 듦 | P2 (조각 버리기 기능이 먼저 필요, 2-3 참고) |
| A10 | 플레이어 앞으로 복귀 | — | 매 방문 후, 다음 질문 전 | 플레이어 앞 (`ReturnPoint`) / 플레이어 | 걸어와서 마주보기 | 들고 온 증거는 손에 유지 | **P0** |
| A11 | 단서 쪽 보며 질문 | `Ask` | `Current` 질문이 바뀔 때 | 제자리 | 의문의 단서 방향으로 몸 돌리기 + `PointCustom` | 없음 | P1 |
| A12 | 말투 단계 제스처 | — | 의심도 단계 변화 ([말투 단계](MOM_AI.md#의심도에-따른-말투)) | 제자리 | 천사: Idle / 싸해짐: 팔짱 / 화남: `Threatening` / 분노 이상: `AngryPoint` | 없음 | P1 |
| A13 | 비상금 발견 → 전화하러 감 | (관심 돌리기 이벤트) | `MoneyFound` | 봉투 자리 → 화면 밖 | 봉투 집기 → 휴대폰 들고 걸어 나감 | 봉투를 손에 듦 | P2 (봉투 오브젝트가 먼저 필요) |
| A14 | 엔딩 연출 | — | `Ending` 확정 | 플레이어 앞 | 들킴: 다가와 등짝 스매싱 직전 암전 (실제 타격 없음) / 반쯤: "엄마 다 알고 있다?" 하며 돌아섬 / 해피: 루틴 마저 하러 감 / 고백: 말투 단계대로 혼냄 | 없음 | P2 |
| A15 | 고양이 보기 | `Inspect cat` | `cat is_at` 주장 확인 (미구현) | 고양이 근처 | 고양이 쪽 보기 | 없음 | P3 (판정 추가 필요) |

**P0만 붙여도** "엄마가 실제로 화분을 보러 가고, 베란다에서 빨래를 걷어 거실 빨래통에 넣고, 돌아와서 묻는다"가 성립한다.

### 행동에 필요한 장소

| 장소 | `Place` | 확인 지점 필요 | 비고 |
| --- | --- | --- | --- |
| 현관 | `Entrance` | O | 입장 위치(`momInsidePosition`) 재사용 가능 |
| 거실 화분 탁자 | `LivingRoom` | O | 원형 탁자 화분 앞 |
| 화분 뒷면 | `PotBack` | O (LivingRoom과 같은 자리여도 됨) | |
| 베란다 | `Veranda` | O | 건조대와 화분 선반 6자리를 둘 다 볼 수 있는 자리 |
| 거실 빨래통 | **신규** (A4 전용) | O | 판정에는 안 쓰므로 Walker 전용 목적지로 둬도 된다 |
| 소파 | `Sofa` | O | 소파 앞쪽 바닥 틈 |
| 쓰레기통 (부엌 입구) | `TrashCan` | O | 기획의 `kitchen` 이동을 겸한다 |
| 청소기 | `Vacuum` | **동적** | 청소기가 움직이므로 현재 위치 기준으로 서는 곳을 계산 |
| 아이 방 문 | **신규** `KidsDoor` (P2) | O | 엄마는 들어가지 않는다 |
| 플레이어 앞 | **신규** `ReturnPoint` | O | A10 복귀용 |

## 4. 구조 설계안

판정 코드(`MomConversation`, UnityEngine 비의존)는 그대로 두고 실행 레이어만 추가한다.

```
MomConversation (판정, 순수 C#)
   └─ PendingAction  ──►  MomCinematicDialogueView.Update
                              └─ MomActionDirector (신규, MonoBehaviour)
                                   ├─ MomWalker          이동
                                   ├─ MomAnimatorBridge  애니메이션 (신규)
                                   ├─ MomActionEffects   월드 변화 (신규)
                                   └─ MomFollowView  플레이어가 따라 걷는 시점 (구현)
                              ◄── 완료 콜백 → conv.Arrived() → RewriteAndPresent
```

### 판정 쪽 최소 변경

1. **`PendingVisit`를 `PendingAction`으로 확장** — `Place`만으로는 "빨래 걷기"와 "베란다 확인"이 구분되지 않는다. 이미 있는 `pendingLaundry` 플래그를 공개 구조체로 노출한다. 이름은 기획 어휘를 따른다.
   ```csharp
   public enum MomActionKind { MoveTo, Inspect, Search, Interact, ResumeRoutine }
   public readonly struct MomAction
   {
       public MomActionKind Kind;   // 기획 행동
       public Place Place;          // 어디서
       public RoutineStep? Routine; // ResumeRoutine일 때 어떤 집안일 (Laundry 등)
       public IssueId? Issue;       // 어떤 의문 때문에 왔는지 (없으면 루틴)
   }
   public MomAction? PendingAction { get; }
   ```
   `RoutineStep`은 지금 private이므로 공개로 바꾼다.
2. **루틴 `Entrance` / `LivingRoom`도 `WaitForVisits`일 때 대기** — 지금은 `Laundry`만 기다린다. `LivingRoom`이 기다리지 않으면 엄마가 현관에서 화분 상태를 말하게 된다.
3. **방문 후 복귀** — 판정 쪽 변경 없이 Director가 "다음 질문이 생겼고 엄마가 플레이어 앞이 아니면 먼저 복귀"를 처리한다. 복귀 완료까지 전송을 막는다 (`CanSend`에 `director.Busy` 조건 추가).
4. **새로 본 관찰 반환** — `Arrived()`가 이번 방문에서 새로 기록한 `Obs` 목록을 돌려주게 한다 (`Look()`이 이미 반환함). Director가 "조각 꺼내 들기", "비상금 집기" 같은 연출을 고를 수 있다.
5. **비상금 이후 건너뛰기 유지** — `MoneyFound`면 남은 루틴과 확인을 건너뛴다는 기존 규칙은 그대로. Director는 A13만 재생하고 대기 중인 이동을 취소한다.

### 실행 쪽 신규 컴포넌트

| 컴포넌트 | 책임 | 비고 |
| --- | --- | --- |
| `MomActionDirector` | `PendingAction` 하나를 받아 이동 → 수행 → 완료 콜백. 동시에 하나만. `generation`이 바뀌면 취소. | `MomCinematicDialogueView.Update`의 `walker.GoTo` 블록을 이걸로 교체 |
| `MomAnimatorBridge` | 상태 이름으로 `CrossFade`. 없는 상태는 대체 동작으로 폴백 (예: 쪼그리기가 없으면 `Sitting`). | `MomWalker`의 `Speed` 파라미터 대신 `Walk`/`Idle` 상태 전환 사용 |
| `MomActionEffects` | 월드 변화: 빨래 걷기(옷걸이 비우기 + `LaundryBasket` 수납), 화분 회전 후 복귀, 찾은 조각·필레아·봉투를 엄마 손에 붙이기 | 스냅샷은 이미 확정됐으므로 판정에 영향 없음. 순수 연출 |
| `MomFollowView` | 플레이어 시점이 엄마를 따라 걷는다 | 구현됨 |
| `MomInspectionPoint` 확장 | `performState`(애니메이션 이름), `performSeconds`, `cameraHint` | 기존 필드 유지 |

빨래 걷기에 필요한 공개 API: `HouseInteractionController.Hanger.SetGarment`와 `Entry`가 `internal`이다. 엄마가 옷을 걷으려면 "옷걸이의 옷을 비우고 그 옷의 `HouseholdItemId`를 돌려주는" 공개 메서드가 필요하다. 수납은 [수납 API](HOUSEHOLD_RECEIVERS.md#다른-상호작용에서-호출하기)대로 `receiver.TryReceive(id)`를 부르고, 원본 옷을 숨기는 일은 호출 측에서 한다.

### 시간 처리 주의

- `HouseMomSequence`는 API 키 창에서만 `timeScale = 0`. 입장 코루틴은 `unscaledDeltaTime`, `MomWalker`는 `Time.deltaTime`을 쓴다. Director는 **unscaled로 통일**한다.
- `MomWalker.giveUpSeconds`(15초) 안전장치는 유지한다.

## 5. 씬·에셋 준비 체크리스트

### 코드 없이 먼저 할 일

- [x] `com.unity.ai.navigation` 패키지 추가, `House_MomAdded` 바닥에 `NavMeshSurface` 굽기 (현관 문턱, 베란다 미닫이문 통과 확인. 미닫이문이 닫혀 있으면 엄마가 여는 동작도 필요)
- [x] (런타임에 붙임) 엄마 프리팹(`Mom_Expressions`)에 `NavMeshAgent` + `MomWalker` 추가 (반경 0.25, 높이 1.6 정도)
- [ ] 확인 지점 배치: Entrance, LivingRoom, PotBack, Veranda, 빨래통, Sofa, TrashCan, ReturnPoint (Vacuum은 동적)
- [ ] 엄마 오른손 본에 `HandAnchor` 빈 오브젝트
- [ ] (P2) 비상금 봉투 오브젝트, 고양이 장난감·장난감 바구니 위치 확인

### 애니메이션 확보 (Mixamo 등)

| 상태 이름 | 쓰는 행동 | 대체 가능 |
| --- | --- | --- |
| `Idle` | 모든 대기 | **필수** — 없으면 제스처 마지막 포즈로 굳는다 |
| `LookDown` (허리 숙여 보기) | A2, A6 | `Idle` + 상체 IK |
| `Crouch` / `Kneel` | A7, A8, A9 | `Sitting` |
| `Reach` (팔 뻗어 걷기) | A4 | `PointCustom` |
| `PickUp` | A6, A8, A9, A13 | 생략 가능 |
| `PhoneCall` | A13 | 생략 가능 |
| `CrossArms` | A12 싸해짐 | `Threatening` |

`Mom_Expressions.controller`에 위 상태를 추가하고, 걷기는 `Walk` 상태 전환으로 처리한다 (`Speed` 블렌드 트리는 만들지 않아도 된다).

## 6. 구현 순서

| 단계 | 내용 | 완료 기준 |
| --- | --- | --- |
| 1 | 판정 쪽 변경 (`PendingAction`, Entrance/LivingRoom 대기, 새 관찰 반환) | `WaitForVisits=false`일 때 기존 결과와 완전히 같다 |
| 2 | NavMesh + 확인 지점 + `MomWalker` 연결, `HouseMomSequence`가 walker를 `Configure`에 전달 | 빨래가 널린 판에서 엄마가 베란다까지 걸어갔다 와서 질문한다 |
| 3 | `MomActionDirector` + 복귀(A10) + 카메라 추적 | 방문 중 전송이 막히고 복귀 후 열린다. 엄마가 화면 밖으로 사라지지 않는다 |
| 4 | P0 수행 동작 (A2, A4 + 빨래통 수납, A5) | 빨래를 걷은 뒤 건조대가 비고 거실 빨래통에 접힌 빨래가 보인다 |
| 5 | 스냅샷 공백 채우기 (2-3 표: paint 단계, stucky, toy, glue None) | 아래 데이터 정의 테스트가 실제 씬에서도 같은 관찰을 낸다 |
| 6 | P1 (A1, A6, A7, A8, A11, A12) | 데이터 정의 테스트 #17이 실제로 재생된다 |
| 7 | P2 (A3, A9, A13, A14) — 비상금 오브젝트, 조각 버리기 기능 선행 | 데이터 정의 테스트 #19, #20 |

### 검증 시나리오

판정 결과는 [데이터 정의의 테스트 대화](MOM_AI_DATA.md#테스트-대화와-기대-결과)와 같아야 하고, 여기서는 **행동이 그에 맞게 재생되는지**를 본다.

| 데이터 정의 # | 상황 | 기대 행동 |
| ---: | --- | --- |
| 14, 18 | 단서 없음, 빨래 걷힘 | 입장 → A1 → A2 → 복귀 → 해피 엔딩. API 호출 0회, 베란다에 안 감 |
| 6 | 대체 화분, "뒤쪽도 봐 봐" | A2 → 질문 → A6 화분을 돌려 봄 → 복귀 |
| 7 | "그건 지금도 밖에 있어", 빨래 걷힘 | 베란다 추가 방문(A5) 1회 → 복귀 → 90 |
| 8 | 빨래 널림 | 루틴 A4에서 베란다 → 빈자리 발견 → 빨래통에 넣고 복귀 |
| 16 | "몬스테라 베란다에 옮겼어" + 빨래 널림 | 베란다 방문 하나로 확인과 빨래 걷기를 같이 함 ("간 김에 빨래도 걷어야겠다") |
| 17 | "소파 밑에 장난감이 들어가서…" | A8 소파 수색 → 필레아를 들고 복귀 → "필레아가 왜 여기 뽑혀 있어?!" (식물을 소파 밑에 숨기는 기능이 먼저 필요) |
| 2-2 | 청소기 계기, 청소기 충전기에 있음 | 확인 방문 없이 거실에서 본 기억으로 모순 (`FromMemory`) |
| 19 | 비상금 봉투 드러냄, 빨래 널림 | A4 중 봉투 발견 → A13, 남은 확인 취소 |
| — | 방문 도중 R(새 판) | 이전 방문 콜백이 새 판에 반영되지 않는다 (`generation` 검사) |
| — | 확인 지점이 없는 장소 | 경고 후 즉시 도착, 대화가 멈추지 않는다 |

## 7. 결정이 필요한 것

| 질문 | 선택지 | 권장 |
| --- | --- | --- |
| 엄마가 다른 방에 갈 때 카메라 | (결정) 플레이어가 자동으로 엄마를 따라 걷는다 | `MomFollowView`가 NavMesh로 1.8m 뒤를 따라가며 엄마 머리를 바라본다. 플레이어 조작은 막는다 |
| 방문 중 플레이어 입력 | 막기 / 미리 타이핑 허용 | 타이핑은 허용, 전송만 복귀 후 |
| 애니메이션 확보 | Mixamo 추가 / 기존 6개로 폴백 | 최소 `Idle` 하나는 추가 |
| 빨래 걷기 연출 길이 | 옷마다 하나씩 / 한 번에 | 한 번에 (건조대 3초 + 빨래통 1초). 대화 템포 우선 |
| ~~실제 씬에 없는 기획 화분~~ | — | 결정됨: 기획을 실제 씬에 맞춤 (식물 2종) |
| 코드 이름 바꾸기 | `Stucky`→`Pilea`, `TallPot`→`ReplantedPot`, `SquareSoilGone` 제거, 대사 "스투키"→"필레아" | 바꾼다. 대사는 플레이어에게 보이므로 필수 |
| 엄마가 기억하는 베란다 범위 | 필레아 화분 자리만 / 여섯 자리 모두 | 여섯 자리 모두. 아니면 10% 확률의 흙 테라코타 화분으로 들킬 위험 없이 바꿔치기가 된다 |
| 뽑은 필레아를 숨기는 곳 | (결정) 기능은 그대로 두고 엄마가 생각하지 않는다 | `PileaPlace`는 원래 화분 / 손에 듦 / 흙 화분 / 거실 화분만 남겼다. 테스트 #17·#18 제외 |
| 조각을 쓰레기통에 버리기 | (결정) 기능 없음, 엄마도 생각하지 않는다 | 조각은 소파 밑 / 작업대 / 바닥만. 쓰레기통 확인은 늘 비어 있다 |
| 비상금 | (보류) 관찰을 꺼 둠 | 봉투 오브젝트가 생기면 다시 켠다. A13, 테스트 #19·#20 보류 |
| 엄마의 청소 | (결정) 거실이 지저분할 때만 로봇 청소기를 켠다 | 소파 밑 조각을 끌고 나오면 "이거 뭐야?" +40. 깨끗하면 "집은 깨끗하네" |
| 5분 끝에 떨어지는 화분 | (결정) 깨진 것으로 기록 | 고양이가 마지막 순간 밀어 떨어뜨린 화분이 "없어짐"으로 잡히던 문제 수정 |
| 깨끗한 본드 | (결정) 흔적 없음 | 접착 Clean → `GlueLevel.None` |
| 목 긋기(`Threatening`) | (결정) 경고, 폭발 직전 이상, 들킴·반쯤 들킴 엔딩에만 | Idle은 `PointCustom` 첫 프레임에 멈춘 상태로 대체 |
| 본드 "깔끔히 닦음" | Clean 접착 = 흔적 없음으로 볼지 | 기획 확인 필요 |
| 루틴에 더 넣을 집안일 | 고양이 밥 주기, 장 본 것 정리(쓰레기통 옆 지나감) | 첫 버전은 빨래만. 데이터 정의의 "결정할 것"과 함께 정한다 |


## 구현 현황 (2026-12-22)

- `MomActionDirector`: 판정이 정한 `MomAction`을 재생한다. 현관 둘러보기, 거실 화분 보기, 화분 뒤 돌려보기, 베란다(미닫이문 열기, 빨래 걷어 거실 빨래통에 넣기), 소파·쓰레기통·청소기 쪼그려 보기, 소파 밑 조각 집어 들기, 질문할 때 단서 가리키기, 엔딩 자세.
- `MomAnimatorBridge`: 없는 상태는 기존 동작으로 대체한다. Animator에 `Idle`, `LookDown`, `Crouch`, `Reach` 상태를 같은 이름으로 추가하면 자동으로 쓴다.
- `House_MomAdded`에 `Mom NavMesh`를 구웠다(반경 0.25, 문·움직이는 물건 제외). 가구를 옮기면 다시 구워야 한다.
- 엄마가 움직이는 동안 대답 전송이 막힌다. `HouseMomSequence.momActsInHouse`를 끄면 예전처럼 대사로만 처리한다.
