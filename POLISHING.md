# House 폴리싱 수치 조절 가이드

[House_Polishing.unity](Assets/Scenes/House_Polishing.unity)를 열고 **재생을 멈춘 상태**에서 아래 오브젝트를 선택한다. 표의 값은 이 복사본 기준이다. 필드명은 코드 표기를 썼다. 예를 들어 `heldOffset`은 Inspector에서 **Held Offset**으로 보인다.

> [House.unity](Assets/Scenes/House.unity)는 원격 원본으로 유지한다. 원본의 포획 거리는 0.6 m, 안은 높이 Y는 -0.53 m다. 복사본에서만 두 값을 0.75 m, -0.50 m로 바꿨다. 화분 붕괴 시점 등 공유 스크립트의 동작은 두 씬에 함께 적용된다.

| 바꾸려는 항목 | Hierarchy에서 찾을 이름 | 컴포넌트와 현재 값 |
| --- | --- | --- |
| 고양이 잡는 거리 | `House Cat / Smirk Cat` | `CatCapture.reach` **0.75 m** |
| 안은 고양이 화면 높이 | `House Cat / Smirk Cat` | `CatCapture.heldOffset` **(0, -0.50, 0.43)**. Y를 -0.49로 바꾸면 1 cm 올라간다. |
| 털 뽑기 난이도 | `House Cat / Smirk Cat` | `CatCapture`의 `holdSeconds` 5초, `targetFurAmount` 30가닥, `furPerPluck` 2~4가닥 |
| 하악질 시작 거리 | `House Cat / Smirk Cat` | `CatRestArea`의 `startleRadius` 0.8 m, `quietStartleRadius` 0.3 m |
| E 상호작용 거리 | `HouseholdContainers` | `HouseInteractionController.interactionDistance` 1.5 m |
| 조각이 붙는 범위 | `PlanterRepairRoot` | `PlanterRepairAssembly.snapDistance` 60 px, 화면 높이 1080 px 기준 |
| 본드 제한 시간과 굵기 | `PlanterRepairRoot` | `PlanterGlueMinigame`의 `timeLimit` 30초, `brushRadius` 0.026 m |
| 수리 실패 안내 후 1인칭 복귀 | `PlanterRepairRoot` | `PlanterRepairController.resultDelay` 1.1초. 파편이 떨어지기 시작할 때 복귀한다. |

**값을 저장할 위치** — 이 씬만 조정할 때는 씬 인스턴스를 편집하고 저장한다. 프리팹에 Apply하면 같은 프리팹을 쓰는 다른 씬에도 영향을 줄 수 있다. 실행 중 생성되는 화분은 아래에 연결된 원본 프리팹에서 조절한다. **코드**로 표시한 값은 링크의 메서드나 상수 이름으로 검색한다.

## 1. 플레이어와 카메라

| 오브젝트 → 컴포넌트 | 필드와 현재 값 | 조절 효과 |
| --- | --- | --- |
| `PlayerCapsule` → [FirstPersonController](Assets/Scripts/FirstPersonController.cs) | `MoveSpeed` 4, `SprintSpeed` 6, `QuietWalkSpeed` 1.45 m/s | 걷기, 달리기, Ctrl 조용히 걷기. 조용히 걸을 때의 속도는 고양이의 `fastApproachSpeed` 2.5 m/s보다 낮게 유지한다. |
| 같은 컴포넌트 | `SpeedChangeRate` 10, `RotationSpeed` 1 | 앞은 목표 속도에 도달하는 빠르기, 뒤는 시점 회전 감도다. |
| 같은 컴포넌트 | `JumpHeight` 1.2 m, `Gravity` -15 m/s², `JumpTimeout` 0.1초 | 점프 높이, 중력, 재점프 대기. 가구 위로 올라갈 수 있는지도 확인한다. |
| 같은 컴포넌트 | `BottomClamp` -89°, `TopClamp` 89°, `GroundedRadius` 0.3 m | 상하 시점 한계와 접지 검사 반경. |
| `PlayerCapsule / PlayerCameraRoot` → Transform | 로컬 Position Y 1 m | 서 있는 눈높이. 변경 후 바닥 파편과 선반 윗칸이 조준되는지 확인한다. |
| `PlayerFollowCamera` → Cinemachine Camera → Lens | Field of View 62°, Near Clip Plane 0.035 m | 시야각과 근거리 잘림. `MainCamera`에도 같은 값이 저장돼 있다. 플레이 중에는 추적 카메라의 Lens를 먼저 확인한다. |
| `HouseholdContainers` → [HouseInteractionController](Assets/Scripts/Household/HouseInteractionController.cs) | `interactionDistance` 1.5 m | 화면 중앙에서 쏘는 공통 조준선 길이. 고양이와 츄르는 별도의 거리 검사도 통과해야 한다. |

**조준점과 안내문 · 코드** — [FirstPersonInteraction.OnGUI](Assets/Scripts/FirstPersonInteraction.cs)에서 조준점은 6 × 6 px, 기본 글씨는 18, 안내문 두 줄의 시작 위치는 화면 중앙 아래 18 px와 48 px다.

## 2. 고양이 포획과 털 수집

아래 컴포넌트는 모두 **`House Cat / Smirk Cat`**에 있다. [CatCapture.cs](Assets/Scripts/CatAI/CatCapture.cs)의 새 컴포넌트 초기값과 씬에 저장된 값이 다르다. 예를 들어 `reach`의 초기값은 0.98 m이고 이 씬에서 쓰는 값은 0.75 m다.

| CatCapture 필드 | 현재 값 | 조절할 때 확인할 점 |
| --- | --- | --- |
| `reach` | 0.75 m | 플레이어와 고양이 루트의 수평 거리다. 경계값을 포함한다. 몸통 조준, 가림 여부, 포획 가능 상태는 별도로 검사한다. |
| `treatReach` | 1.5 m | 츄르를 집거나 건넬 때 손 기준점에서 대상까지의 3차원 거리다. |
| `heldOffset` | (0, -0.50, 0.43) m | 카메라 기준 X는 오른쪽, Y는 위, Z는 전방이다. 높이만 조절할 때 Z를 유지하면 화면에서 보이는 크기가 유지된다. |
| `captureSeconds` | 0.65초 | 들어 올리는 속도. `PresentCapture`에서 이 시간의 72%에 목표 위치에 도달한다. |
| `holdSeconds`, `targetFurAmount`, `furPerPluck` | 5초, 30가닥, (2, 4) | 포획 직후부터 시간이 흐른다. 클릭당 양은 양 끝을 포함하며 현재 성공에 8~15회가 필요하다. |
| `shakeDegrees` | 3.5° | 몸부림에 따른 카메라 흔들림 배율. 고양이 자체의 좌우·상하 움직임은 `PresentCapture`에서 조정한다. |
| `releaseHitDegrees`, `releaseKnockback` | 9°, 0.28 m | 반격 때 카메라가 꺾이는 각도와 뒤로 밀리는 거리. |

- **반격 타이밍 · 코드** — `CatCapture`의 `WindupSeconds` 0.28초, `SwipeSeconds` 0.14초, `ContactSeconds` 0.14초, `DropSeconds` 0.38초. 반격 자세는 `PresentReleaseStrike`에서 별도로 보간한다. [SmirkMotion.Strike](Assets/Scripts/CatAI/SmirkMotion.cs)의 앞발 동작과 맞춰 본다.
- **포획 실패 안내 · 코드** — `RestHintSeconds` 2.5초에 두 번째 문구로 바뀌고 `TotalHintSeconds` 5.5초에 끝난다.
- **털 게이지 · 코드** — [HouseCatInteraction.OnGUI](Assets/Scripts/CatAI/HouseCatInteraction.cs)의 `area`는 194 × 194, 오른쪽 여백은 44, 위쪽 시작점은 화면 하단에서 296이다. 각 수치에 화면 배율 `k`가 곱해진다. 게이지 크기와 수집 목표량은 독립적이다.
- **손과 바닥의 털** — Hierarchy에서 `Fur in hand`를 찾아 로컬 Position (0.175, -0.115, 0.44)을 조절한다. 바닥의 `House Cat / Incident - fur evidence`는 Box Collider Size (0.62, 0.11, 0.56) m가 놓기·회수 판정 범위다. 손에 든 `Salmon Treat Stick`의 로컬 Position은 (0.17, -0.14, 0.49)다.

## 3. 고양이의 경계와 이동

**포획 난이도는 거리 세 개를 함께 본다.** 일반 하악질 반경 0.8 m가 잡기 거리 0.75 m보다 크다. 휴식·츄르 상태에서는 하악질 반경이 0.3 m로 줄어든다. 이때 수평 거리 0.3 m 초과, 0.75 m 이하가 근접 반응을 피하면서 잡기 좋은 구간이다. 빠르게 다가가면 거리와 별개로 경계도가 올라간다. 도주·점프 중에는 별도의 포획 조건을 쓴다.

| `House Cat / Smirk Cat`의 컴포넌트 | 필드와 현재 값 | 의미 |
| --- | --- | --- |
| [CatRestArea](Assets/Scripts/CatAI/CatRestArea.cs) | `startleRadius` 0.8 m, `quietStartleRadius` 0.3 m | 가까워지면 정지 중에도 반응한다. 작은 반경은 누워 있을 때, 츄르를 들거나 먹는 중, 식후 효과 중에 적용된다. |
| CatRestArea | `showRadius` 켜짐 | 게임 화면의 거리 표시를 숨기려면 끈다. 판정은 유지된다. |
| [CatAlert](Assets/Scripts/CatAI/CatAlert.cs) | `alertRadius` 4.5 m, `fastApproachSpeed` 2.5 m/s, `restingFootstepRadius` 2 m | 평소에는 접근 방향 속도를 본다. 휴식 중 가까이서 뛰면 옆으로 지나가도 감지한다. |
| CatAlert | `baseline` 65, `gainPerMeter` 18, `calmPerSecond` 7 | 시작 경계도, 빠르게 접근한 거리당 증가량, 초당 회복량이다. 100에 도달하면 분노한다. |
| [CatRoaming](Assets/Scripts/CatAI/CatRoaming.cs) | `walkSpeed` 0.52 m/s, `acceleration` 3.5, `deceleration` 4.5, `turnSpeed` 220°/초 | 배회 속도, 가감속과 회전. |
| CatRoaming | `walksPerVisit` 2, `floorRestSeconds` 0.4초, `furnitureSearchRadius` 12 m, `climbChancePercent` 80 | 바닥 이동 횟수, 정지 시간, 가구 탐색 반경, 접근 후 점프할 확률(%). |
| CatRoaming | `jumpArcHeight` 0.3 m, `perchRestSeconds` 1.5초 | 높은 가구에서는 높이 차에 따라 궤적이 더 높아진다. 일반 배회에서는 가구 위에서 쉰다. Smirk의 점프 시간은 애니메이션으로 정하고, `jumpSeconds` 0.65초는 SmirkMotion이 없을 때 쓴다. |
| CatRoaming | `fleeJumpRate` 1.4배 | 광분 중 공중 동작만 재생한다. 올라가기 약 0.31초, 내려가기 약 0.26초다. 착지 지점이 열려 있으면 즉시 내려뛰고 달리던 속도를 이어간다. 값을 높이면 빨라지고 0으로 두면 준비·착지 동작을 포함한 기존 방식으로 돌아간다. |
| CatRoaming → `TryEscapeJump()` | `runningReach` 1.45 m (코드) | 광분 중 내려뛸 때 가구 가장자리와 바닥 파편을 넘기 위해 추가로 검사하는 수평 거리다. 기존 도약 거리가 이보다 짧으면 두 거리에서 각각 8방향을 검사한다. |
| CatRoaming | `restPrivacyRadius` 0.8 m, `lyingRestSeconds` 8초, `restIntervalSeconds` 10초 | 휴식 시작을 막는 반경, 누워 있는 시간, 다음 휴식까지의 무작위 간격 기준값이다. |
| CatRoaming | `treatApproachSpeed` 0.55 m/s, `eatingSeconds` 4초, `afterTreatSeconds` 15초 | 츄르를 따라오는 속도, 먹는 시간, 식후 포획 기회다. |
| CatRoaming | `angerSeconds` 0.86초, `watchSpeed` 0.75 m/s | 하악질 상태 길이와 주시 중 이동 속도. |
| CatRoaming | `fleeSpeed` 6.8 m/s, `fleeAcceleration` 18, `fleeTurnSpeed` 1200°/초 | 도주 속도와 방향 전환. 플레이어 달리기는 6 m/s다. |
| CatRoaming | `minimumFleeTurnSpeed` 3.4 m/s | 도주 중 방향 전환 시 최소 목표 속도. 0이면 기존처럼 방향을 맞춘 뒤 이동한다. |
| CatRoaming | `minimumFleeSeconds` 7초, `safeDistance` 4.8 m | 최소 도주 시간이 지나고 경계가 풀려야 멈춘다. 안전 거리는 도주 후보 위치를 평가할 때 쓴다. |
| [CatMessImpact](Assets/Scripts/CatAI/CatMessImpact.cs) | `bodyRadius` 0.265 m, `pushSpeed` 2.2 m/s | 도주 중 소품을 미는 범위와 속도 변화량. 대상은 `propLayers`로 정한다. |

**일반 배회 중 원탁 선택률** — `House Cat / PlantTable` → [CatClimbSpot](Assets/Scripts/CatAI/CatClimbSpot.cs) → `Roam Weight`를 조절한다. 현재 원탁은 72, 나머지 8곳은 각각 11이다. 9곳이 모두 후보일 때 원탁 선택률은 72 ÷ (72 + 8 × 11) = **45%**다. 접근이 중단되지 않으면 가구 선택 한 번당 원탁으로 점프할 확률은 45% × 80% = **36%**다.

**광분 도주 중 원탁 선택률** — `House Cat` → [CatRoaming](Assets/Scripts/CatAI/CatRoaming.cs) → `Escape Table`에 `PlantTable`을 연결하고 `Escape Table Chance Percent`로 조절한다. 원탁과 다른 가구에 모두 안전하게 갈 수 있을 때 **45%**로 원탁을 선택한다. 원탁만 가능하면 원탁을 선택하고, 직전에 올라간 가구는 건너뛴다. 도약 지점에 도착하면 장애물을 다시 확인하고 바로 뛴다. 원탁에 놓인 파편은 착지 높이에 반영하며, 복원한 화분은 몸이 닿으면 떨어진다.

## 4. 화분 낙하와 파손

`House Planters` → [HousePlanters](Assets/Scripts/Household/HousePlanters.cs)가 매 판 화분을 생성한다. 시작 직후 탁자에서 떨어지는 화분은 **Clay**다. 아래 프리팹을 열어 `BreakablePlanter`를 편집한다.

| 프리팹 | `breakSpeed` 충돌 속도 기준 | `releaseVelocity` 초기 속도 (X, Y, Z) | `shardSpread` 파편 확산 |
| --- | --- | --- | --- |
| [ClayPlanter](Assets/Environment/Art/Furnishings/Planters/ClayPlanter.prefab) | 3.05 m/s | (0.2, 0.55, -2.65) m/s | 0.72 |
| [FlutedPlanter](Assets/Environment/Art/Furnishings/Planters/FlutedPlanter.prefab) | 1.7 m/s | (0.28, 0, -2.2) m/s | 0.72 |
| [PorcelainPlanter](Assets/Environment/Art/Furnishings/Planters/PorcelainPlanter.prefab) | 1.7 m/s | (0.28, 0, -2.2) m/s | 0.72 |

- **너무 빨리 깨지거나 안 깨질 때** — [BreakablePlanter](Assets/Scripts/PlanterPrototype/BreakablePlanter.cs)의 `breakSpeed`는 충돌 상대 속도의 하한이다. 탁자 끝을 지나 바닥에 닿는지 먼저 확인한다. 세 프리팹의 `releaseSpin`은 (-1.8, 0.35, 0.65) rad/s다.
- **흙이 쏟아지는 양과 크기** — 프리팹 내부 `Soil spill` → [SoilSpillEffect](Assets/Scripts/PlanterPrototype/SoilSpillEffect.cs). `pourDuration` 1.45초, `initialGrainsPerSecond` 1900, `outletRadius` 0.065 m, `moundRadius` 0.54 m, `moundHeight` 0.085 m다. 흙을 쏟는 동안은 수리를 시작할 수 없다.
- **교체 화분 구성 · 코드** — [PlanterRules.Balcony](Assets/Scripts/Household/PlanterRules.cs)는 여섯 자리 중 세 자리에 종류별 한 개씩을 보장한다. 나머지 세 자리의 추첨 비율은 Clay 10%, Fluted 45%, Porcelain 45%다. `roll < 10`, `roll < 55`는 누적 경계값이다.
- **발각 확률** — `House Planters` → `HousePlanters.chances`의 `both`, `ceramicOnly`, `plantOnly`, `neither`, `missingPot`, `missingPlant`는 모두 -1(미설정)이다. 0~100은 퍼센트다. 현재 `TryRollDetection`을 호출하는 게임 흐름이 없어 값만 바꿔도 판정이 자동 실행되지는 않는다.

## 5. 조립, 접착, 붕괴

Hierarchy에서 **`PlanterRepairRoot`**를 선택한다. 접착만 반복하려면 `PlanterRepairController.startAtGlueStageForTesting`을 켜고 Play한다. 이 모드에서 R로 접착부터 재시작할 수 있다. 일반 플레이를 확인할 때는 다시 끈다.

### 조작과 화면

| 컴포넌트 | 필드와 현재 값 | 조절 효과 |
| --- | --- | --- |
| [PlanterRepairCamera](Assets/Scripts/PlanterPrototype/Repair/PlanterRepairCamera.cs) | `orthographicSize` 0.65, `minimumHorizontalSize` 0.88 | 첫 값을 키우면 더 넓게 보인다. 좁은 화면은 두 번째 값으로 가로 범위를 확보한다. 각도와 중심은 자식 `RepairCameraPose`의 Transform에서 바꾼다. |
| [PlanterRepairAssembly](Assets/Scripts/PlanterPrototype/Repair/PlanterRepairAssembly.cs) | `pileSize` (0.45, 0.4) m, `snapDistance` 60 | 조각 더미의 X·Z 분포와 스냅 허용 거리다. 조각과 정답의 화면상 중심을 비교한다. 허용 거리는 720p에서 40 px, 1080p에서 60 px다. |
| [PlanterRepairInput](Assets/Scripts/PlanterPrototype/Repair/PlanterRepairInput.cs) | `dragThreshold` 5 px, `rotationSensitivity` 0.3 | 드래그 시작 거리와 우클릭 회전 감도다. 회전 감도는 접착 단계에도 쓰인다. |
| [PlanterRepairVisual](Assets/Scripts/PlanterPrototype/Repair/PlanterRepairVisual.cs) | `guideColor`, `targetColor`, `crackWidth` 0.006 m, `crackWidthMultiplier` 1.5 | 기본 윤곽색, 정답 강조색, 검은 균열선 두께다. 현재 두께는 0.009 m다. |
| [PlanterGlueView](Assets/Scripts/PlanterPrototype/Repair/PlanterGlueView.cs) | `cursorHeight` 180, `timerBottleHeight` 260, `progressFontSize` 88 | 본드 커서, 남은 양 표시 병, 접착률 글씨의 UI 크기다. 커서 크기를 바꿔도 도포 반경은 유지된다. |

### 본드 난이도

[PlanterGlueMinigame](Assets/Scripts/PlanterPrototype/Repair/PlanterGlueMinigame.cs)에서 조절한다.

| 필드 | 현재 값 | 의미 |
| --- | --- | --- |
| `moveDuration`, `instructionDuration` | 0.65초, 1.2초 | 화분 이동과 안내가 동시에 시작된다. 둘 중 긴 시간이 지난 후 제한 시간이 줄어든다. |
| `timeLimit` | 30초 | 실제 시간 기준이다. 화면을 돌리는 동안에도 감소한다. |
| `brushRadius` | 0.026 m | 처음 누를 때의 반지름이다. 지름은 5.2 cm다. |
| `heldRadiusFraction`, `shrinkDuration` | 0.3, 0.85초 | 계속 누르면 0.85초 동안 반지름이 30%까지 줄어든다. 뗐다 다시 누르면 원래 굵기로 돌아온다. |

**성공 기준 · 코드** — `ClassifyCoverage`에서 0~1 비율로 비교한다. **30% 이하**는 붕괴, **30% 초과~70% 이하**는 접착 자국이 남는 수리, **70% 초과**는 깨끗한 수리다. Inspector의 `resultModels[].minimumPercent`는 외형 선택용이며 성공 판정과 별개다.

### 결과 표시와 1인칭 복귀

| 바꾸고 싶은 동작 | 조절 위치 | 현재 동작 |
| --- | --- | --- |
| 결과를 읽는 시간 | [PlanterRepairController](Assets/Scripts/PlanterPrototype/Repair/PlanterRepairController.cs) → `resultDelay` | 1.1초. 조각·본드 부족 안내 및 접착 결과에 적용된다. 조립 중 Esc 취소는 이 대기를 건너뛴다. |
| 성공 후 완료 문구 | 같은 컴포넌트 → `successDelay` | 1.2초 후 복귀한다. 접착 결과 대기와 별도다. |
| 파편이 흩어지는 정도 | [PlanterRepairCollapse](Assets/Scripts/PlanterPrototype/Repair/PlanterRepairCollapse.cs) → `outwardSpeed`, `slideSpeed` | 중심 바깥쪽 0.38 m/s, 탁자 밖으로 미는 방향 1.4 m/s다. 방향은 `collapseAnchor`의 전방을 따른다. |
| 파편을 밀어 주는 시간 | 같은 컴포넌트 → `collapseDuration` | 2.4초 동안 미끄러짐을 보조한 뒤 마찰을 복원한다. 이 동안 파편 재수집은 잠시 막힌다. |
| 시점 복귀와 붕괴 순서 | **코드** → `PlanterRepairController.CollapseAndExit` | `RestoreFirstPerson()`과 파편 해제를 같은 프레임에 실행한다. `collapseDuration`을 늘려도 시점 복귀는 늦어지지 않는다. |

## 6. 집안일과 소품

| 항목 | 위치 | 현재 값과 주의점 |
| --- | --- | --- |
| 손에 든 옷 | `HouseholdContainers` → `HouseInteractionController` | `holdPosition` (0, -0.008, 0.405), `holdEulerAngles` (-15, 0, 0), `heldDisplaySize` 0.27. 회전값은 손에 든 파편에도 쓰인다. |
| 쓰레받기와 빗자루 | 같은 컴포넌트 | `panPosition` (-0.28, -0.16, 0.405), `panSize` 0.29. `broomPosition` (0.30, -0.185, 0.41), `broomSize` 0.38. 좁은 화면에서는 좌우 간격이 줄어든다. |
| 화분과 식물 | **코드** → [HousePlanters.Carry](Assets/Scripts/Household/HousePlanters.cs) | 위치 (X, -0.255, 0.54), X는 화면비에 따라 최대 0.265. 회전 (-10, 155, 4), 표시 크기 0.30. |
| 화분 파편 | **코드** → [HouseRepair.Use](Assets/Scripts/Household/HouseRepair.cs) | `Held.Carry`의 위치 (0.20, -0.145, 0.49), 크기 0.21. 탁자와 소파 밑 배치는 `RestShard`에서 조절한다. |
| 수납 용량 | **코드** → [ItemReceiver.Capacity](Assets/Scripts/Household/ItemReceiver.cs) | 빨래통 5개, 쓰레기통·쓰레받기 9개. 변경 시 누적 모델 단계 수와 `HouseholdContainers` → `HouseholdItems.items`의 `stackHeight`도 확인한다. |
| 문·창문·서랍 | Hierarchy 검색 `t:HouseOpening` → [HouseOpening](Assets/Scripts/HouseOpening.cs) | `duration`은 현재 24개 모두 0.55초다. 개별 이동량과 각도는 `panels` 안의 열린 위치·회전과 닫힌 위치·회전으로 정한다. |
| 로봇청소기 | `RobotVacuum` → [RobotVacuumDrive](Assets/Scripts/RobotVacuumDrive.cs) | 기본 정지 상태다. 컴포넌트를 켜면 주행한다. `speed` 0.48 m/s, `acceleration` 1.15 m/s², `turnSpeed` 125°/초, `waitBeforeReverse` 1.25초, `brushRPM` 138. `route`의 두 좌표는 월드 X와 Z다. |

## 7. 사운드와 실험용 타이머

- **공통 음량 · 코드** — [SoundManager](Assets/Scripts/SoundManager.cs)는 첫 호출에 생성된다. `SoundManager.Instance`의 `SetMasterVolume`, `SetBGMVolume`, `SetSFXVolume`에 0~1을 전달한다. 초기값은 모두 1이다. `SetMuted(true)`로 음소거한다. 3D 효과음 최대 동시 재생 수는 `MaxSpatialSources` 16개다.
- **현재 개별 재생음 · 코드** — [CatRoaming](Assets/Scripts/CatAI/CatRoaming.cs)의 `AudioSource.PlayClipAtPoint` 마지막 인수가 하악질 음량 0.75다. 음원 교체는 `Smirk Cat` → `CatRoaming.hiss`에서 한다. 실험 씬 문자 알림은 [PlanterCountdownView.Notify](Assets/Scripts/PlanterPrototype/PlanterCountdownView.cs)의 `PlayOneShot`을 쓴다. 두 소리는 현재 공통 매니저의 음량 설정을 거치지 않는다.
- **카운트다운 실험 씬 전용** — [VaseModifying_Countdown](Assets/Scenes/VaseModifying_Countdown.unity) 또는 [VaseRepairMinigame_Countdown](Assets/Scenes/VaseRepairMinigame_Countdown.unity)의 `VaseTest - Planter Prototype` → `PlanterDemoController` → `countdown`에서 조절한다. 독백 `reactionSeconds` 2.25초, 문자 `messageSeconds` 3.75초, 타이머 등장 `revealSeconds` 1.2초, 상단 이동 `dockingSeconds` 0.9초다. 총 제한 시간은 [PlanterCountdown.Duration](Assets/Scripts/PlanterPrototype/PlanterCountdown.cs)의 300초다. 이 연출은 통합 House 씬에 연결되어 있지 않다.

## 조절 후 확인

1. **포획** — 현재 기준으로 도주·점프 중 0.75 m에서 잡히고 0.76 m에서 차단되는지 본다. 안은 자세와 반격에서 얼굴·앞발이 잘리거나 카메라를 뚫지 않는지도 확인한다.
2. **화분** — 조립 중 Esc, 접착률 30% 이하, 제한 시간 만료를 각각 시험한다. 파편이 떨어지는 순간 1인칭 조작이 돌아오고 이후 조각을 다시 주울 수 있어야 한다. 30% 초과와 70% 초과 결과도 구분한다.
3. **회귀 검사** — Unity 배치 모드의 `-executeMethod`에 복사본은 [HouseCatValidation.RunPolishing](Assets/Editor/HouseCatValidation.cs), 원본은 `HouseCatValidation.RunHouse`를 사용한다. 공유 화분 동작은 원본에서 [HousePlanterValidation.RunHouse](Assets/Editor/HousePlanterValidation.cs)와 `HousePlanterValidation.RunHouseGlue`로 확인한다. 의도적으로 기준값을 변경했다면 검사에 고정된 기대값과 [기능 명세](jam/SPEC.md)도 함께 검토한다.
