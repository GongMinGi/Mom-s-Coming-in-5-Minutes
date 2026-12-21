using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MomsComing
{
    /// <summary>Only the held meshes use temporary URP materials. World items can share the originals.</summary>
    internal sealed class HeldItemShadows
    {
        readonly Dictionary<Renderer, Material[]> originals = new();
        readonly Dictionary<Material, Material> variants = new();

        // Refresh after a transfer as well. Some children may now belong to the world bin.
        public void Apply(Transform item)
        {
            RestoreRenderers();
            foreach (var part in item.GetComponentsInChildren<Renderer>(true))
            {
                var materials = part.sharedMaterials;
                originals.Add(part, materials);
                part.shadowCastingMode = ShadowCastingMode.Off;
                part.receiveShadows = false;
                var held = (Material[])materials.Clone();
                for (int i = 0; i < held.Length; i++)
                {
                    var source = held[i];
                    if (!source || !source.HasProperty("_ReceiveShadows")) continue;
                    if (!variants.TryGetValue(source, out var copy))
                    {
                        copy = new Material(source) { hideFlags = HideFlags.HideAndDontSave };
                        copy.SetFloat("_ReceiveShadows", 0);
                        copy.EnableKeyword("_RECEIVE_SHADOWS_OFF");
                        variants.Add(source, copy);
                    }
                    held[i] = copy;
                }
                part.sharedMaterials = held;
            }
        }

        void RestoreRenderers()
        {
            foreach (var pair in originals)
            {
                if (!pair.Key) continue;
                pair.Key.sharedMaterials = pair.Value;
                pair.Key.shadowCastingMode = ShadowCastingMode.On;
                pair.Key.receiveShadows = true;
            }
            originals.Clear();
        }

        public void Release()
        {
            RestoreRenderers();
            foreach (var copy in variants.Values) Object.Destroy(copy);
            variants.Clear();
        }
    }
}
