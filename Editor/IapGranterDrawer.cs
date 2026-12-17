using System.Linq;
using RiseOn.Core.Editor;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Iap.Editor {
    /// <summary>Keeps the reference header outside the animated content and offers a fold only for visible children.</summary>
    [DrawerPriority(DrawerPriorityLevel.SuperPriority)]
    internal sealed class IapGranterDrawer : OdinValueDrawer<IIapGranter> {
        private readonly LazyPolymorphicReferenceField reference = new();
        internal static bool Applies(InspectorProperty property) => property?.BaseValueEntry != null &&
            typeof(IIapGranter).IsAssignableFrom(property.BaseValueEntry.BaseValueType);

        internal static bool HasVisibleChildren(InspectorProperty property) {
            return property != null && property.Children.Any(child => child.State.Visible);
        }

        protected override void DrawPropertyLayout(GUIContent label) {
            label ??= Property.Label;
            var row = EditorGUILayout.GetControlRect();
            var value = row;
            if (label != null) {
                value.xMin = row.x + EditorGUIUtility.labelWidth + Section.LabelGap;
                var prefix = Rect.MinMaxRect(row.x, row.y, value.xMin - Section.LabelGap, row.yMax);
                if (HasVisibleChildren(Property)) {
                    var expanded = EditorGUI.Foldout(prefix, Property.State.Expanded, label, true);
                    if (expanded != Property.State.Expanded) {
                        Property.State.Expanded = expanded;
                        if (Event.current.alt) Section.SetExpandedRecursively(Property, expanded);
                    }
                } else GUI.Label(prefix, label, Section.CutLabel);
            }

            reference.Draw(value, Property, Applies);

            if (!HasVisibleChildren(Property)) return;
            var showChildren = Section.BeginFade(Property, Property.State.Expanded);
            try {
                if (showChildren) foreach (var child in Property.Children) if (child.State.Visible) child.Draw();
            } finally { Section.EndFade(); }
        }
    }
}