using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace MomsComing
{
    // Draw the hands over the room, with normal depth testing between the held meshes.
    internal sealed class HeldItemView
    {
        readonly Dictionary<GameObject, int> layers = new();
        readonly List<Renderer> parts = new();
        Camera view;
        Camera overlay;
        List<Camera> stack;
        int originalMask;
        int layer = -1;
        bool drawing;

        public void Begin(Camera camera, Transform item, Transform otherHand)
        {
            if (drawing || !item || !item.gameObject.activeInHierarchy) return;
            if (view != camera || !overlay)
            {
                Dispose();
                layer = LayerMask.NameToLayer("HeldItem");
                if (layer < 0) return;
                stack = camera.GetUniversalAdditionalCameraData().cameraStack;
                if (stack == null) return;
                view = camera;
                var child = new GameObject("Held items") { hideFlags = HideFlags.DontSave };
                child.transform.SetParent(view.transform, false);
                overlay = child.AddComponent<Camera>();
                overlay.cullingMask = 1 << layer;
                overlay.useOcclusionCulling = false;
                overlay.nearClipPlane = .01f;
                var data = overlay.GetUniversalAdditionalCameraData();
                data.renderType = CameraRenderType.Overlay;
                // A new URP overlay clears depth by default while preserving the room color.
                data.renderShadows = false;
                stack.Add(overlay);
            }

            overlay.fieldOfView = view.fieldOfView;
            overlay.aspect = view.aspect;
            overlay.enabled = true;
            drawing = true;
            originalMask = view.cullingMask;
            view.cullingMask &= ~overlay.cullingMask;
            Show(item);
            if (otherHand) Show(otherHand);
        }

        void Show(Transform item)
        {
            // The dustpan can gain or transfer contents without changing hands.
            item.GetComponentsInChildren(false, parts);
            foreach (var part in parts)
            {
                var obj = part.gameObject;
                if (layers.TryAdd(obj, obj.layer)) obj.layer = layer;
            }
            parts.Clear();
        }

        public void End()
        {
            if (!drawing) return;
            drawing = false;
            if (overlay) overlay.enabled = false;
            if (view) view.cullingMask = originalMask;
            foreach (var entry in layers)
                if (entry.Key) entry.Key.layer = entry.Value;
            layers.Clear();
        }

        public void Dispose()
        {
            End();
            if (overlay)
            {
                stack.Remove(overlay);
                Object.Destroy(overlay.gameObject);
            }
            overlay = null;
            view = null;
            stack = null;
        }
    }
}
