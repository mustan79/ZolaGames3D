using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Accessibility;
using UnityEngine.UI;

namespace ZolaJourney
{
    public sealed partial class JourneyUI
    {
        AccessibilityHierarchy accessibilityTree;
        bool accessibilityDirty = true;
        readonly List<Action> updateAccessibilityValues = new List<Action>();
        readonly Vector3[] accessibilityCorners = new Vector3[4];
        readonly Dictionary<HoldControl, Coroutine> heldAccessibilityActions = new Dictionary<HoldControl, Coroutine>();

        void LateUpdate()
        {
            if (!Application.isMobilePlatform || menu == null) return;
            if (!AssistiveSupport.isScreenReaderEnabled)
            {
                accessibilityTree = null;
                accessibilityDirty = true;
                updateAccessibilityValues.Clear();
                return;
            }

            if (accessibilityDirty || AssistiveSupport.activeHierarchy != accessibilityTree)
            {
                accessibilityDirty = false;
                RebuildAccessibility();
            }

            foreach (var update in updateAccessibilityValues) update();
        }

        void RebuildAccessibility()
        {
            var next = new AccessibilityHierarchy();
            updateAccessibilityValues.Clear();
            Canvas.ForceUpdateCanvases();
            if (menu.gameObject.activeInHierarchy) AddAccessibleChildren(next, menu);
            else if (modal.gameObject.activeInHierarchy) AddAccessibleChildren(next, modal);
            else
            {
                if (hud.gameObject.activeInHierarchy) AddAccessibleChildren(next, hud);
                if (controls.gameObject.activeInHierarchy) AddAccessibleChildren(next, controls);
            }
            AddTextNode(next, status);
            accessibilityTree = next;
            AssistiveSupport.activeHierarchy = next;
        }

        void AddAccessibleChildren(AccessibilityHierarchy tree, Transform parent)
        {
            foreach (Transform child in parent)
            {
                if (!child.gameObject.activeInHierarchy) continue;
                if (child.TryGetComponent(out Button button))
                {
                    var rect = (RectTransform)child;
                    string label = button.GetComponentInChildren<Text>().text;
                    label = label switch
                    {
                        "←" => "Sola bak",
                        "→" => "Sağa bak",
                        "↑" => "Yukarı bak",
                        "↓" => "Aşağı bak",
                        _ when int.TryParse(label, out _) => "Çanta yuvası " + label,
                        _ => label
                    };
                    var node = AddAccessibleNode(tree, label, rect, AccessibilityRole.Button);
                    node.invoked += () =>
                    {
                        if (!button.isActiveAndEnabled || !button.IsInteractable()) return false;
                        if (button.TryGetComponent(out HoldControl control)) StartAccessibleHold(control, button.name);
                        else button.onClick.Invoke();
                        return true;
                    };
                }
                else if (child.TryGetComponent(out InputField field))
                {
                    var node = AddAccessibleNode(tree, ((Text)field.placeholder).text, (RectTransform)child, AccessibilityRole.TextField);
                    node.invoked += () =>
                    {
                        if (!field.isActiveAndEnabled || !field.IsInteractable()) return false;
                        field.Select();
                        field.ActivateInputField();
                        return true;
                    };
                    updateAccessibilityValues.Add(() =>
                    {
                        if (field != null && node.value != field.text) node.value = field.text;
                    });
                }
                else if (child.TryGetComponent(out Slider slider))
                {
                    string label = slider == stamina ? "Enerji" : slider == musicVolume ? "Müzik sesi" : "Doğa sesleri";
                    var node = AddAccessibleNode(tree, label, (RectTransform)child,
                        slider == stamina ? AccessibilityRole.StaticText : AccessibilityRole.Slider);
                    if (slider != stamina)
                    {
                        node.incremented += () => slider.value += (slider.maxValue - slider.minValue) * .1f;
                        node.decremented += () => slider.value -= (slider.maxValue - slider.minValue) * .1f;
                    }
                    updateAccessibilityValues.Add(() =>
                    {
                        if (slider == null) return;
                        string value = Mathf.RoundToInt(Mathf.InverseLerp(slider.minValue, slider.maxValue, slider.value) * 100) + " yüzde";
                        if (node.value != value) node.value = value;
                    });
                }
                else if (child.TryGetComponent(out Text label)) AddTextNode(tree, label);
                else AddAccessibleChildren(tree, child);
            }
        }

        void AddTextNode(AccessibilityHierarchy tree, Text text)
        {
            if (text == null || string.IsNullOrWhiteSpace(text.text)) return;
            var node = AddAccessibleNode(tree, text.text, text.rectTransform, AccessibilityRole.StaticText);
            if (text == status || text == details || text == message || text == eventTimer)
                updateAccessibilityValues.Add(() =>
                {
                    if (text != null && node.label != text.text) node.label = text.text;
                });
        }

        AccessibilityNode AddAccessibleNode(AccessibilityHierarchy tree, string label, RectTransform rect, AccessibilityRole role)
        {
            var node = tree.AddNode(label);
            if (rect == null) return node;
            node.role = role;
            var scroll = rect.GetComponentInParent<ScrollRect>();
            node.frameGetter = () => rect == null ? UnityEngine.Rect.zero : AccessibleFrame(rect, scroll);
            if (scroll != null)
                node.focusChanged += (_, focused) =>
                {
                    if (focused && rect != null && scroll != null) RevealAccessibleItem(scroll, rect);
                };
            return node;
        }

        Rect AccessibleFrame(RectTransform rect, ScrollRect scroll)
        {
            rect.GetWorldCorners(accessibilityCorners);
            Vector3 bottom = accessibilityCorners[0];
            Vector3 top = accessibilityCorners[2];
            if (scroll != null)
            {
                scroll.viewport.GetWorldCorners(accessibilityCorners);
                float minimum = accessibilityCorners[0].y;
                float maximum = accessibilityCorners[2].y;
                bottom.y = Mathf.Clamp(bottom.y, minimum, maximum - 1);
                top.y = Mathf.Clamp(top.y, bottom.y + 1, maximum);
            }
            return UnityEngine.Rect.MinMaxRect(bottom.x, Screen.height - top.y, top.x, Screen.height - bottom.y);
        }

        static void RevealAccessibleItem(ScrollRect scroll, RectTransform rect)
        {
            var viewport = scroll.viewport;
            var visible = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, viewport);
            var item = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, rect);
            float range = scroll.content.rect.height - viewport.rect.height;
            if (range <= 0) return;
            float offset = item.max.y > visible.max.y ? item.max.y - visible.max.y
                : item.min.y < visible.min.y ? item.min.y - visible.min.y : 0;
            if (offset == 0) return;
            scroll.StopMovement();
            scroll.verticalNormalizedPosition = Mathf.Clamp01(scroll.verticalNormalizedPosition + offset / range);
        }

        void StartAccessibleHold(HoldControl control, string name)
        {
            if (heldAccessibilityActions.TryGetValue(control, out var action)) StopCoroutine(action);
            heldAccessibilityActions[control] = StartCoroutine(HoldForAccessibility(control, name));
        }

        IEnumerator HoldForAccessibility(HoldControl control, string name)
        {
            if (name == "Koş") client.MobileForward = 1;
            control.Hold(true);
            yield return new WaitForSecondsRealtime(name == "Koş" || name == "İleri" || name == "Geri" ? 1.4f : .24f);
            control.Hold(false);
            if (name == "Koş" && client.MobileForward == 1) client.MobileForward = 0;
            heldAccessibilityActions.Remove(control);
        }

        void OnDestroy()
        {
            if (Application.isMobilePlatform && accessibilityTree != null
                && AssistiveSupport.activeHierarchy == accessibilityTree)
                AssistiveSupport.activeHierarchy = null;
        }
    }
}
