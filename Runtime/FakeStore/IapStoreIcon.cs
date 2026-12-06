using UnityEngine;
using UnityEngine.UIElements;

namespace RiseOn.Iap {
    internal enum IapStoreMark { Check, Close, Clock, Next }

    internal sealed class IapStoreIcon : VisualElement {
        internal IapStoreMark Mark { get; }
        private readonly Color tint;

        internal IapStoreIcon(IapStoreMark mark, Color tint, float size = 24) {
            Mark = mark;
            this.tint = tint;
            pickingMode = PickingMode.Ignore;
            style.width = style.height = size;
            style.minWidth = size;
            style.flexShrink = 0;
            generateVisualContent += Draw;
        }

        private void Draw(MeshGenerationContext context) {
            var painter = context.painter2D;
            painter.strokeColor = tint;
            painter.lineWidth = Mathf.Min(contentRect.width, contentRect.height) / 12;
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;
            var center = contentRect.center;
            var scale = Mathf.Min(contentRect.width, contentRect.height) / 24;
            switch (Mark) {
                case IapStoreMark.Check:
                    painter.BeginPath();
                    painter.MoveTo(center + new Vector2(-6, 0) * scale);
                    painter.LineTo(center + new Vector2(-2, 4) * scale);
                    painter.LineTo(center + new Vector2(6, -4) * scale);
                    painter.Stroke();
                    break;
                case IapStoreMark.Close:
                    painter.BeginPath();
                    painter.MoveTo(center + new Vector2(-5, -5) * scale);
                    painter.LineTo(center + new Vector2(5, 5) * scale);
                    painter.MoveTo(center + new Vector2(5, -5) * scale);
                    painter.LineTo(center + new Vector2(-5, 5) * scale);
                    painter.Stroke();
                    break;
                case IapStoreMark.Clock:
                    painter.BeginPath();
                    for (var i = 0; i <= 64; i++) {
                        var angle = i * Mathf.PI * 2 / 64;
                        var point = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (8 * scale);
                        if (i is 0) painter.MoveTo(point);
                        else painter.LineTo(point);
                    }
                    painter.ClosePath();
                    painter.Stroke();
                    painter.BeginPath();
                    painter.MoveTo(center + new Vector2(0, -5) * scale);
                    painter.LineTo(center);
                    painter.LineTo(center + new Vector2(4, 2) * scale);
                    painter.Stroke();
                    break;
                case IapStoreMark.Next:
                    painter.BeginPath();
                    painter.MoveTo(center + new Vector2(-3, -6) * scale);
                    painter.LineTo(center + new Vector2(3, 0) * scale);
                    painter.LineTo(center + new Vector2(-3, 6) * scale);
                    painter.Stroke();
                    break;
            }
        }
    }
}