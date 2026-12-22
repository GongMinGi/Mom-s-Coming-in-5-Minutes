using System;
using System.Collections.Generic;
using MomsComing.PlanterPrototype;
using UnityEngine;
using Shape = Home.HouseholdItems.Shape;

namespace Home
{
    public enum ReceiverKind { TrashBin, Dustpan, LaundryBasket }

    /// <summary>Receives completed deposits. Input, pickup and source visibility belong to the caller.</summary>
    [DisallowMultipleComponent]
    public sealed class ItemReceiver : MonoBehaviour
    {
        [SerializeField] ReceiverKind kind;
        [SerializeField] HouseholdItems catalog;

        readonly List<(HouseholdItems.Entry item, Transform display)> contents = new();

        public ReceiverKind Kind => kind;
        public HouseholdItems Catalog => catalog;
        public int Count => contents.Count;
        public int Capacity => kind == ReceiverKind.LaundryBasket ? 5 :
            kind == ReceiverKind.TrashBin ? 9 + (catalog ? catalog.RuntimeTrashCount : 0) : 9;
        public HouseholdItemId GetItemId(int index) => contents[index].item.id;
        public event Action<ItemReceiver> ContentsChanged;

        public bool CanReceive(HouseholdItemId id)
        {
            if (!isActiveAndEnabled || catalog == null || Count >= Capacity) return false;
            var entry = catalog.Find(id);
            return entry != null && entry.owner == null && entry.displayModel != null &&
                   (entry.shape == Shape.FoldedClothes) == (kind == ReceiverKind.LaundryBasket);
        }

        public bool CanReceive(Transform source) =>
            catalog != null && catalog.TryGetId(source, out var id) && CanReceive(id);

        public bool TryReceive(Transform source) =>
            catalog != null && catalog.TryGetId(source, out var id) && TryReceive(id);

        /// <summary>Accept a unique scene item once, even if the caller already hid its source.</summary>
        public bool TryReceive(HouseholdItemId id)
        {
            if (!CanReceive(id)) return false;
            var entry = catalog.Find(id);
            var display = Instantiate(entry.displayModel, transform, false);
            Receive(entry, display);
            return true;
        }

        public bool CanReceiveSoil(SoilSpillEffect soil) =>
            isActiveAndEnabled && kind == ReceiverKind.Dustpan && catalog && Count < Capacity &&
            soil && soil.CanCollect;

        public bool TryReceiveSoil(SoilSpillEffect soil)
        {
            if (!CanReceiveSoil(soil)) return false;
            // Arrange controls the root pose; the child retains the compact soil proportions.
            var display = new GameObject("Collected soil");
            display.transform.SetParent(transform, false);
            var model = new GameObject("Soil mound");
            model.transform.SetParent(display.transform, false);
            model.transform.localScale = new Vector3(.11f, .025f, .08f);
            model.AddComponent<MeshFilter>().sharedMesh = soil.moundMesh;
            model.AddComponent<MeshRenderer>().sharedMaterial = soil.moundMaterial;
            var entry = catalog.RegisterSoil(display);
            soil.Collect();
            Receive(entry, display);
            return true;
        }

        void Receive(HouseholdItems.Entry entry, GameObject display)
        {
            display.name = $"Stored {entry.id}";
            entry.owner = this;
            contents.Add((entry, display.transform));
            Arrange();
            RecordTidying(entry);
            ContentsChanged?.Invoke(this);
        }

        public bool CanTransferTo(ItemReceiver target) =>
            isActiveAndEnabled && kind == ReceiverKind.Dustpan && Count > 0 &&
            target != null && target.isActiveAndEnabled && target.kind == ReceiverKind.TrashBin &&
            catalog != null && target.catalog == catalog && Count + target.Count <= target.Capacity;

        /// <summary>Empty this dustpan into a bin in collection order. No partial transfers.</summary>
        public bool TryTransferTo(ItemReceiver target)
        {
            if (!CanTransferTo(target)) return false;
            foreach (var part in contents)
            {
                part.item.owner = target;
                part.display.SetParent(target.transform, false);
                target.contents.Add(part);
                target.RecordTidying(part.item);
            }
            contents.Clear();
            target.Arrange();
            ContentsChanged?.Invoke(this);
            target.ContentsChanged?.Invoke(target);
            return true;
        }

        private void RecordTidying(HouseholdItems.Entry item)
        {
            // Sweeping into a dustpan and emptying it are separate steps. Award the
            // cleanup only when the trash reaches the bin, once for this scene item.
            if (kind == ReceiverKind.Dustpan) return;
            int reduction = kind == ReceiverKind.LaundryBasket ? 3 : 2;
            string actionId = $"tidy:{catalog.GetEntityId()}:{(int)item.id}";
            MomsComing.MomAI.GameplaySuspicionManager.Instance?.RecordAction(actionId, -reduction);
        }

        /// <summary>Reset display and ownership only. The caller restores the world items.</summary>
        public void ClearContents()
        {
            if (Count == 0) return;
            foreach (var part in contents)
            {
                part.item.owner = null;
                part.display.gameObject.SetActive(false);
                Destroy(part.display.gameObject);
            }
            contents.Clear();
            ContentsChanged?.Invoke(this);
        }

        // Small objects share a row. Peels, packets and folded garments span both sides.
        // Reflow only on a deposit/transfer, using each model's measured resting thickness.
        void Arrange()
        {
            bool pan = kind == ReceiverKind.Dustpan;
            bool basket = kind == ReceiverKind.LaundryBasket;
            float floor = basket ? .012f : pan ? .028f : .026f;
            float left = 0, right = 0;
            for (int i = 0; i < Count; i++)
            {
                var (item, display) = contents[i];
                bool narrow = item.shape == Shape.Paper || item.shape == Shape.Can;
                bool useLeft = left <= right;
                float y = narrow ? Mathf.Min(left, right) : Mathf.Max(left, right);
                float top = y + item.stackHeight;
                if (!narrow || useLeft) left = top;
                if (!narrow || !useLeft) right = top;

                float x = narrow ? (useLeft ? -1 : 1) * (pan ? .067f : .052f) : 0;
                float yaw = basket ? 0 : ((i * 37 + (int)item.id * 11) % 23 - 11) * (narrow ? 1 : 2);
                float width = basket ? 1 : pan ? .98f : narrow ? .87f : .82f;
                float thickness = item.shape switch
                {
                    Shape.Peel => .69f,
                    Shape.Packet => .90f,
                    _ => 1f
                };
                display.localPosition = new Vector3(x, y, 0);
                display.localRotation = Quaternion.Euler(0, yaw, 0);
                display.localScale = new Vector3(width, thickness, width);
            }

            // The dustpan lives inside the Z-up Furnishings model. Its pivot is by the handle.
            float limit = basket ? .36f : pan ? .285f : .408f;
            float compress = Mathf.Min(1, limit / Mathf.Max(left, right));
            var frame = pan ? Quaternion.Euler(90, 0, 0) : Quaternion.identity;
            foreach (var part in contents)
            {
                var display = part.display;
                var p = display.localPosition;
                p.y = floor + p.y * compress;
                if (pan) p.z = .089f;
                display.SetLocalPositionAndRotation(frame * p, frame * display.localRotation);
                var s = display.localScale;
                s.y *= compress;
                display.localScale = s;
            }
        }
    }
}
