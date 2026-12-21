# House 화분과 식물

`Assets/Environment/Art/Furnishings/Planters`의 FBX와 프리팹은 Unity 1단위가 1m다. 화분과 흙의 원점은 화분 바닥 중앙이다. 식물 원점은 뿌리 흙덩이 바닥 중앙이다.

| 종류 | 폭 × 깊이 × 높이 (cm) | 도자기 삼각형 | 흙 삼각형 | 식물 로컬 Y (m) |
| --- | --- | ---: | ---: | ---: |
| Clay · 기존 테라코타 | 43.6 × 43.6 × 33 | 2,812 | 1,628 | 0.137 |
| Fluted · 청록 골무늬 | 47 × 47 × 29 | 6,920 | 2,540 | 0.105 |
| Porcelain · 둥근 사각 도자기 | 38 × 38 × 35.5 | 4,040 | 1,900 | 0.165 |

- `*Pot.fbx`에는 몸통 4개, 테두리 4개, 바닥 1개가 들어 있다. 몸통과 테두리의 균열은 엇갈려 맞물리고 바닥에는 불규칙한 높이로 깨진 옆벽이 남는다. 각 메시의 피벗은 해당 조각 경계 상자의 중심이다. `*Soil.fbx`는 같은 이름의 화분 안쪽에 맞춘 흙이다. 빈 화분으로 쓰려면 흙을 끈다.
- `Broadleaf.prefab`은 기존 넓은 잎 식물(83.9 × 81.2 × 90.6cm, 3,230삼각형), `Pilea.prefab`은 새 둥근 잎 식물(72 × 67.8 × 86.3cm, 7,718삼각형)이다. 각각 잎과 줄기, 짧은 뿌리와 붙은 흙이 같은 Rigidbody 아래에 있다.
- `*Planter.prefab`은 식물을 심은 파손용 완성본이다. 기존 `BreakablePlanter9`와 같은 순서로 `ceramicShards[0..7]`은 둘레를 따라 몸통과 테두리가 번갈아 오고, 8은 바닥이다. 모든 조각에 MeshCollider, Rigidbody, PlanterShardInteractable이 붙는다. 조립 가이드에서 정점을 읽을 수 있도록 화분 FBX에 Read/Write를 켰다.

## 씬과 재사용

`House.unity`와 `House_Cat_Planters.unity`의 `HousePlanters`는 시작할 때 거실 화분과 베란다 화분 6개를 생성한다. 세 도자기의 UV0에 면별 접합 정보를 저장한다. V가 -2인 경우 U가 1인 외벽만 조립 윤곽과 접착 판정에 사용한다. 이렇게 하면 유약 색이 바뀌어도 균열이 끊기지 않고, 단면과 내벽에는 접착 점수가 붙지 않는다. 표식이 없는 기존 미니게임 모델은 첫 번째 서브메시를 사용한다.

`House_Original.unity`의 거실 `IncidentPlanter`에는 Clay와 Broadleaf, 베란다 `SparePot2`에는 Fluted와 Pilea가 들어 있다. `SparePot1`은 흙이 꺼진 Clay, `SparePot3`은 흙이 켜진 Porcelain이다. 두 예비 화분에는 식물을 꽂을 `PlantSocket`이 있다. 예비 화분 자체를 깨뜨릴 때는 같은 종류의 완성 프리팹을 사용한다.

1. 심은 화분의 `Planter body`에서 `BreakablePlanter.Release()`를 호출하면 충돌 시 파손된다. 연출에서 직접 깰 때는 `Fracture(impactPoint, velocity)`를 호출한다. 새 키 입력은 등록하지 않았다.
2. 파손 후 `plantBody`가 재사용할 식물이다. `looseSoil`은 흘러나와 사라지는 흙이다. `spill.IsPouring`이 끝나면 식물의 뿌리 흙덩이만 보인다.
3. 옮겨 심을 때 `plantBody`를 키네마틱으로 바꾸고 루트의 충돌체 둘을 끈다. 대상의 흙을 켜고 `PlantSocket` 아래에 식물을 넣어 로컬 위치와 회전을 초기화한다. 원래 화분의 `ResetPrototype()` 또는 `CompleteRepair()`를 호출하면 기존 시스템이 같은 식물을 원래 화분으로 돌려놓는다.
