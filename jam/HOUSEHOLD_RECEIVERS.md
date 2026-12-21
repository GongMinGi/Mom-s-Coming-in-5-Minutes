# House 수납 API

`House_Copy.unity`의 `TrashBin`, `Dustpan`, `LaundryBasket`에 `Home.ItemReceiver`가 붙어 있다. 세 용기는 `HouseholdContainers`의 `Home.HouseholdItems`를 공유한다. 쓰레기통과 쓰레받이는 거실 쓰레기 9개를, 빨래통은 건조대 옷 5벌을 받는다.

수납할 때는 쓰레기 원본 FBX와 `FoldedLaundry`의 개별 모델을 사용한다. `FillStages`에는 수량별 고정 모델 23개를 별도로 보관한다.

## House_Copy에서 플레이하기

게임 화면 중앙의 조준점을 대상에 맞추고 2.5m 안에서 E를 누른다. 화분 씬과 같은 `FirstPersonInteraction`이 조준, 가림 판정, 안내, 입력과 손에 들기를 담당한다. `HouseInteractionController`는 생활 상호작용을 처리한다. 화분 미니게임과 카운트다운은 기존 씬에서만 실행된다.

- 현관문, 아이 방 문, 베란다 미닫이문, 거실 창, 베란다 외창, 아이 방 창, 신발장 서랍, 옷장 문은 닫힌 채 시작한다. 손에 물건을 들어도 E로 열고 닫을 수 있다. 복사본에서는 개별 숫자키를 사용하지 않는다.
- 베란다에서 쓰레받이에 E를 누르면 왼손에 쓰레받이, 오른손에 빗자루를 든다. 거실 쓰레기를 하나씩 담고 한 개 이상 담았으면 쓰레기통에서 E로 모두 비운다. 두 도구는 손에 남는다. 베란다 원래 자리의 바닥 테두리에 E로 반납하면 두 도구가 각자 제자리로 돌아가고 담긴 내용물도 유지된다.
- 건조대에서 옷을 한 벌씩 걷는다. 빈 옷걸이 어디에나 다시 걸거나 거실의 고정된 빨래통에 넣을 수 있다. 옷을 걷거나 쓰레받이를 드는 행동은 빈손일 때만 가능하다.

손에 든 물체와 쓰레받이 속 내용물은 그림자를 드리우거나 받지 않는다. 쓰레받이를 반납하거나 옷을 다시 걸거나 쓰레기를 비우면 월드에 놓인 물체는 원래 머터리얼로 돌아가고 그림자가 켜진다. 화분 조각도 같은 규칙을 사용한다.

`House_Copy`의 로봇청소기는 주차 상태로 시작한다. `RobotVacuumDrive`를 활성화하면 저장된 경로를 따라 주행한다.

## 다른 상호작용에서 호출하기

기존 코드에서 이미 결정한 대상과 원본을 넘긴다. 아래 예시는 대상의 자식 콜라이더와 회수한 원본의 Transform을 받는다.

```csharp
using Home;
using UnityEngine;

bool TryDeposit(Collider target, Transform collected)
{
    var receiver = target.GetComponentInParent<ItemReceiver>();
    return receiver != null && receiver.TryReceive(collected);
}
```

- `true`가 반환되면 수납 표시가 끝난 상태다. 원본을 숨기거나 제거하고 손에 든 상태를 해제하는 일은 호출 측에서 처리한다. `false`이면 수납 상태는 그대로 유지된다.
- 원본의 자식 Transform이나 비활성화된 원본도 인식한다. 원본을 파괴하거나 복제본으로 교체할 경우 그 전에 `catalog.TryGetId(original, out var id)`로 ID를 보관하고, 수납할 때 `receiver.TryReceive(id)`를 호출한다. `catalog`는 어느 용기에서나 `receiver.Catalog`로 얻는다.
- `CanReceive(source)` 또는 `CanReceive(id)`로 미리 확인할 수 있다. 실제 성공 여부는 `TryReceive` 반환값으로 판단한다. 잘못된 종류, 미등록 물체, 이미 담긴 ID, 꽉 찼거나 비활성화된 용기는 거절한다.
- 쓰레기는 원본과 같은 FBX를, 옷은 해당 옷의 색과 무늬를 맞춘 접힌 모델을 표시한다. 같은 종류인 캔 02와 캔 07은 별도 ID로 관리한다. 표시용 모델에는 상호작용 컴포넌트나 콜라이더가 없다.

## 쓰레받이 비우기와 상태 조회

`dustpan.TryTransferTo(trashBin)`은 기존 쓰레기 뒤에 쓰레받이 내용물을 담긴 순서대로 전부 옮긴다. 빈 쓰레받이, 잘못된 대상, 용량 부족 등으로 실패하면 양쪽 모두 그대로 유지된다. 사전 확인은 `dustpan.CanTransferTo(trashBin)`으로 한다.

`Kind`, `Count`, `Capacity`로 종류와 수량을 확인하고 `GetItemId(index)`로 수납 순서에 따라 0부터 조회한다. `ContentsChanged`는 상태가 바뀐 용기마다 해당 `ItemReceiver`를 인자로 한 번씩 동기 호출된다.

수납 상태는 플레이 중에만 유지된다. `ClearContents()`는 해당 용기의 표시를 지우고 ID를 다시 받을 수 있게 한다. 원본 복구는 호출 측에서 처리한다.
