using System;
using System.Collections.Generic;
using UnityEngine;

namespace Home
{
    // Suffixes match the nine individual objects in LivingRoomTrash.
    public enum HouseholdItemId
    {
        None = 0,
        TornSnackBag01 = 1, DentedCan02 = 2, CrumpledPaper03 = 3, BananaPeel04 = 4,
        CrumpledPaper05 = 5, TornSnackBag06 = 6, DentedCan07 = 7, BananaPeel08 = 8,
        CrumpledPaper09 = 9,
        StripedTee = 10, SageShirt = 11, HoneyTee = 12, LilacDress = 13, CreamShirt = 14
    }

    /// <summary>Scene-local mapping. Never changes the source object or its interaction state.</summary>
    [DisallowMultipleComponent]
    public sealed class HouseholdItems : MonoBehaviour
    {
        public enum Shape { Paper, Can, Peel, Packet, FoldedClothes, Soil }

        [Serializable]
        internal sealed class Entry
        {
            public HouseholdItemId id;
            public Transform source;
            public GameObject displayModel;
            public Shape shape;
            [Min(.001f)] public float stackHeight;
            [NonSerialized] public ItemReceiver owner;
        }

        [SerializeField] Entry[] items = Array.Empty<Entry>();
        readonly List<Entry> runtimeItems = new();
        int nextRuntimeId = 1000;
        internal System.Collections.Generic.IReadOnlyList<Entry> Entries => items;
        internal int RuntimeTrashCount => runtimeItems.Count;

        // Each collected spill is one load, with a fresh identity even after a pot breaks again.
        internal Entry RegisterSoil(GameObject display)
        {
            var entry = new Entry { id = (HouseholdItemId)nextRuntimeId++, source = display.transform,
                displayModel = display, shape = Shape.Soil, stackHeight = .025f };
            runtimeItems.Add(entry);
            return entry;
        }

        /// <summary>아직 쓰레기통이나 쓰레받기에 들어가지 않은 쓰레기 개수 (빨래는 세지 않는다)</summary>
        public int LooseTrashCount
        {
            get
            {
                int count = 0;
                foreach (var entry in items)
                    if (entry.shape != Shape.FoldedClothes && entry.owner == null) count++;
                return count;
            }
        }

        /// <summary>Resolve the actual scene object or one of its children, including inactive ones.</summary>
        public bool TryGetId(Transform source, out HouseholdItemId id)
        {
            if (source != null)
            {
                foreach (var entry in items)
                    if (entry.source != null && source.IsChildOf(entry.source))
                    {
                        id = entry.id;
                        return true;
                    }
                foreach (var entry in runtimeItems)
                    if (entry.source != null && source.IsChildOf(entry.source))
                    {
                        id = entry.id;
                        return true;
                    }
            }
            id = HouseholdItemId.None;
            return false;
        }

        internal Entry Find(HouseholdItemId id)
        {
            if (id != HouseholdItemId.None)
            {
                foreach (var entry in items)
                    if (entry.id == id) return entry;
                foreach (var entry in runtimeItems)
                    if (entry.id == id) return entry;
            }
            return null;
        }
    }
}
