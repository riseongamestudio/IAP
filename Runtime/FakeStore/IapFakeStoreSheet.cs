using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Purchasing;
using UnityEngine.UIElements;

namespace RiseOn.Iap {
    /// <summary>The fake store's interactive payment sheet, independent of the game's UI.</summary>
    internal sealed class IapFakeStoreSheet : MonoBehaviour {
        public enum Answer { Buy, Cancel, Decline, ApproveLater, DeclineLater }

        /// <summary>Which store's sheet stands in, and in which appearance.</summary>
        internal readonly struct Look {
            public readonly bool Apple;
            public readonly bool Dark;

            public Look(bool apple, bool dark) {
                Apple = apple;
                Dark  = dark;
            }

            /// <summary>The store the build buys from and the appearance it shows in: in the Editor, the active build target and the Editor's theme.</summary>
            public static Look Current {
                get {
                    return new Look(AppleStore(), DarkAppearance());

                    // Which store the build buys from: in the Editor, the active build target's.
                    static bool AppleStore() {
#if UNITY_EDITOR
                        return UnityEditor.EditorUserBuildSettings.activeBuildTarget is UnityEditor.BuildTarget.iOS;
#endif

#pragma warning disable CS0162 // Unreachable code detected
                        return Application.platform is RuntimePlatform.IPhonePlayer;
#pragma warning restore CS0162 // Unreachable code detected
                    }

                    // The device's dark appearance: in the Editor, the Editor's theme, as the pack's other Editor stand-ins take it.
                    static bool DarkAppearance() {
#if UNITY_EDITOR
                        return UnityEditor.EditorGUIUtility.isProSkin;
#endif

#pragma warning disable CS0162 // Unreachable code detected
#if UNITY_IOS && !UNITY_EDITOR
                        if (Application.platform is RuntimePlatform.IPhonePlayer) return RiseOnIapDarkAppearance();
#endif
                        if (Application.platform is not RuntimePlatform.Android) return false;

                        // Configuration.UI_MODE_NIGHT_MASK and UI_MODE_NIGHT_YES.
                        using var player        = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                        using var activity      = player.GetStatic<AndroidJavaObject>("currentActivity");
                        using var resources     = activity.Call<AndroidJavaObject>("getResources");
                        using var configuration = resources.Call<AndroidJavaObject>("getConfiguration");
                        return (configuration.Get<int>("uiMode") & 0x30) == 0x20;
#pragma warning restore CS0162 // Unreachable code detected
                    }
                }
            }
        }

        private sealed class Palette {
            public Color Surface, Card, Ink, Muted, Rule, Accent, OnAccent, Good, Bad, Chip, ChipInk, Dim;
        }

        private static readonly (string Label, Answer Answer)[] testCards = {
            ("Test card, always approves", Answer.Buy),
            ("Test card, always declines", Answer.Decline),
            ("Slow test card, approves after a few seconds", Answer.ApproveLater),
            ("Slow test card, declines after a few seconds", Answer.DeclineLater)
        };

        private const float OpenTime = 0.28f;
        private const float CloseTime = 0.18f;
        private const float ResultTime = 1.4f;
        private const float PageTime = 0.12f;

        private static readonly Palette playLight = new() {
            Surface = Hex(0xFFFFFF), Ink = Hex(0x1F1F1F), Muted = Hex(0x444746), Rule = Hex(0xC4C7C5), Accent = Hex(0x01875F), OnAccent = Color.white,
            Good = Hex(0x1E8E3E), Bad = Hex(0xD93025), Chip = Color.clear, ChipInk = Hex(0x1F1F1F), Dim = new Color(0, 0, 0, .32f)
        };

        private static readonly Palette playDark = new() {
            Surface = Hex(0x131314), Ink = Hex(0xE3E3E3), Muted = Hex(0xC4C7C5), Rule = Hex(0x444746), Accent = Hex(0x00A173), OnAccent = Color.white,
            Good = Hex(0x6DD58C), Bad = Hex(0xF2B8B5), Chip = Color.clear, ChipInk = Hex(0xE3E3E3), Dim = new Color(0, 0, 0, .6f)
        };

        // Apple's glass lets the game through, and nothing dims the game behind it.
        private static readonly Palette appleLight = new() {
            Surface = new Color(.95f, .95f, .97f, .94f), Card = Color.white, Ink = Color.black, Muted = Hex(0x8A8A8E), Rule = Hex(0xC6C6C8), Accent = Hex(0x0088FF),
            OnAccent = Color.white, Good = Hex(0x0088FF), Bad = Hex(0xFF383C), Chip = new Color(0, 0, 0, .06f), ChipInk = Color.black, Dim = Color.clear
        };

        private static readonly Palette appleDark = new() {
            Surface = new Color(.14f, .14f, .15f, .94f), Card = Hex(0x2C2C2E), Ink = Color.white, Muted = Hex(0x8D8D93), Rule = Hex(0x38383A), Accent = Hex(0x0091FF),
            OnAccent = Color.white, Good = Hex(0x0091FF), Bad = Hex(0xFF4245), Chip = new Color(1, 1, 1, .1f), ChipInk = Color.white, Dim = Color.clear
        };

        internal static Vector2? ScreenSize;
        private static IapFakeStoreSheet current;

        private PanelSettings panel;
        private VisualElement root, shade, sheet, main, cards, strip, page, nextPage;
        private Action<Answer> answered;
        private ProductMetadata product;
        private IapProductType type;
        private Palette colors;
        private Look look;
        private IapStoreFeedback feedback;
        private bool followTheme, wide, closing, choosingCards;
        private int card;
        private float clock, nextThemePoll, pageClock, resultLeft = -1;
        private Answer resultAnswer;

        public static void Show(ProductMetadata product, IapProductType type, int sortingOrder, Action<Answer> answered) {
            Show(product, type, Look.Current, sortingOrder, answered, true);
        }

        internal static void Show(ProductMetadata product, IapProductType type, Look look, int sortingOrder, Action<Answer> answered, bool followTheme = false) {
            if (current != null) {
                Debug.LogWarning($"{nameof(IapFakeStore)}: a purchase sheet is open already, so this one ends as canceled");
                answered(Answer.Cancel);
                return;
            }

            var host = new GameObject(nameof(IapFakeStoreSheet), typeof(UIDocument));
            DontDestroyOnLoad(host);
            var context = host.AddComponent<IapFakeStoreSheet>();
            current = context;
            context.product = product;
            context.type = type;
            context.look = look;
            context.followTheme = followTheme;
            context.answered = answered;
            try {
                context.feedback = new IapStoreFeedback(host, look.Apple);
                context.panel = ScriptableObject.CreateInstance<PanelSettings>();
                context.panel.sortingOrder = sortingOrder;
                context.panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                context.panel.referenceResolution = new Vector2Int(400, 720);
                context.panel.screenMatchMode = PanelScreenMatchMode.Expand;
                context.panel.themeStyleSheet = Resources.Load<ThemeStyleSheet>("IapFakeStoreTheme");
                if (!context.panel.themeStyleSheet) throw new InvalidOperationException("IAP's fake store theme is missing.");
                var document = host.GetComponent<UIDocument>();
                document.panelSettings = context.panel;
                context.root = document.rootVisualElement;
                context.root.name = "iap-modal";
                context.root.focusable = true;
                context.root.AddToClassList("iap-modal");
                context.root.RegisterCallback<NavigationCancelEvent>(e => { context.Cancel(); e.StopPropagation(); });
                context.root.RegisterCallback<NavigationMoveEvent>(e => {
                    if (e.direction is NavigationMoveEvent.Direction.None) return;
                    MoveFocus(context, e.direction is NavigationMoveEvent.Direction.Up or NavigationMoveEvent.Direction.Left or NavigationMoveEvent.Direction.Previous);
                    context.root.focusController.IgnoreEvent(e);
                    e.StopPropagation();
                });
                context.root.RegisterCallback<KeyDownEvent>(e => {
                    if (e.keyCode is KeyCode.Tab) {
                        MoveFocus(context, e.shiftKey);
                        e.StopPropagation();
                    }
                }, TrickleDown.TrickleDown);
                context.Build();
                context.root.schedule.Execute(() => context.sheet.Q<Button>()?.Focus()).ExecuteLater(20);
            } catch {
                if (current == context) current = null;
                Destroy(host);
                throw;
            }

            static void MoveFocus(IapFakeStoreSheet context, bool backward) {
                if (context.closing || context.resultLeft >= 0 || context.nextPage != null) return;
                var controls = context.sheet.Query<Button>().Where(button => button.enabledInHierarchy && button.resolvedStyle.display is not DisplayStyle.None && button.worldBound.height > 0 && button.visible).ToList();
                controls.RemoveAll(button => Hidden(button));

                if (controls.Count is 0) return;
                var focused = context.root.focusController.focusedElement as VisualElement;
                var index = controls.FindIndex(button => button == focused);
                controls[index < 0 ? (backward ? controls.Count - 1 : 0) : (index + (backward ? controls.Count - 1 : 1)) % controls.Count].Focus();

                static bool Hidden(VisualElement element) {
                    for (; element != null; element = element.parent) {
                        if (element.resolvedStyle.display is DisplayStyle.None) return true;
                    }
                    return false;
                }
            }
        }

        private void Build() {
            RiseOn.Core.UIToolkitTheme.Apply(root, look.Dark);
            colors = look.Apple ? look.Dark ? appleDark : appleLight : look.Dark ? playDark : playLight;
            var screen = ScreenSize ?? new Vector2(Screen.width, Screen.height);
            wide = screen.x > screen.y;
            root.Clear();
            cards = strip = nextPage = null;
            root.EnableInClassList("iap-dark", look.Dark);
            root.EnableInClassList("iap-light", !look.Dark);
            root.style.color = colors.Ink;
            shade = new VisualElement { name = "Dim" };
            shade.AddToClassList("iap-shade");
            shade.RegisterCallback<ClickEvent>(_ => Cancel());
            root.Add(shade);

            sheet = new VisualElement { name = "Sheet" };
            sheet.AddToClassList("iap-sheet");
            sheet.style.backgroundColor = colors.Surface;
            sheet.style.maxWidth = look.Apple ? new StyleLength(388) : wide ? new StyleLength(560) : new StyleLength(StyleKeyword.None);
            sheet.style.marginBottom = look.Apple ? 6 : 0;
            if (look.Apple) {
                sheet.style.borderTopLeftRadius = sheet.style.borderTopRightRadius = 34;
                sheet.style.borderBottomLeftRadius = sheet.style.borderBottomRightRadius = 34;
            }
            sheet.RegisterCallback<ClickEvent>(e => e.StopPropagation());
            root.Add(sheet);
            var scroll = new ScrollView(ScrollViewMode.Vertical) { name = "Pages" };
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            scroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            scroll.AddToClassList("iap-pages");
            sheet.Add(scroll);
            main = new VisualElement { name = "Purchase" };
            scroll.Add(main);
            page = main;
            var scale = Mathf.Min(screen.x / 400, screen.y / 720);
            if (!look.Apple && ScreenSize == null && scale > 0) scroll.contentContainer.style.paddingBottom = 16 + Screen.safeArea.yMin / scale;
            if (look.Apple) BuildApple(this);
            else BuildPlay(this);
            if (!look.Apple) {
                cards = new VisualElement { name = "Payment Methods" };
                scroll.Add(cards);
                cards.style.display = DisplayStyle.None;
                var header = Row(cards);
                ActionButton(header, "Back", () => Open(false));
                Label(header, "Payment methods", 20);
                Label(cards, "Fake store test account", 14, true);
                for (var i = 0; i < testCards.Length; i++) {
                    var index = i;
                    var button = ActionButton(cards, "", () => {
                        card = index;
                        Open(false);
                    }, name: "Card" + i);
                    button.style.flexDirection = FlexDirection.Row;
                    button.style.alignItems = Align.Center;
                    var selected = new IapStoreIcon(IapStoreMark.Check, colors.ChipInk) { name = "Selected" };
                    selected.style.visibility = card == i ? Visibility.Visible : Visibility.Hidden;
                    selected.style.marginRight = 8;
                    button.Add(selected);
                    Label(button, testCards[i].Label, 14);
                }
                if (choosingCards) {
                    main.style.display = DisplayStyle.None;
                    cards.style.display = DisplayStyle.Flex;
                    page = cards;
                }
            }
            if (resultLeft >= 0) DrawResult(false);
            sheet.SetEnabled(feedback.Ready && !closing);
            Place(closing ? 1 - Mathf.Pow(Mathf.Clamp01(clock / CloseTime), 2) : 1 - Mathf.Pow(1 - Mathf.Clamp01(clock / OpenTime), 3));

            static void BuildApple(IapFakeStoreSheet context) {
                context.strip = new VisualElement { name = "Fake Store" };
                context.strip.AddToClassList("iap-test-strip");
                context.Label(context.strip, "Fake Store:", 12, true);
                context.ActionButton(context.strip, "Decline", () => context.Commit(Answer.Decline));
                context.ActionButton(context.strip, "Ask to Buy: yes", () => context.Commit(Answer.ApproveLater));
                context.ActionButton(context.strip, "Ask to Buy: no", () => context.Commit(Answer.DeclineLater));
                context.sheet.Insert(0, context.strip);
                var header = Row(context.main);
                var title = context.Label(header, "Fake Store", 22);
                title.style.flexGrow = 1;
                context.CloseButton(header);
                var box = new VisualElement();
                box.AddToClassList("iap-card");
                box.style.backgroundColor = context.colors.Card;
                context.main.Add(box);
                var productRow = Row(box);
                var icon = new VisualElement { name = "Icon" };
                icon.AddToClassList("iap-icon");
                icon.style.width = icon.style.minWidth = icon.style.height = 52;
                icon.style.backgroundColor = Hex(0x01875F);
                productRow.Add(icon);
                var productNames = new VisualElement();
                productNames.style.flexGrow = productNames.style.flexShrink = 1;
                productRow.Add(productNames);
                context.Label(productNames, context.product.localizedTitle, 16);
                context.Label(productNames, Application.productName, 14, true);
                var subscription = context.type is IapProductType.Subscription;
                context.Label(productNames, subscription ? "Subscription" : "In-App Purchase", 14, true);
                context.Rule(box);
                context.Label(box, context.product.localizedPriceString, 19).style.unityFontStyleAndWeight = FontStyle.Bold;
                context.Label(box, subscription ? "Cancel anytime in Settings > Apple Account at least a day before each renewal date. Plan automatically renews until canceled." : "One-time charge", 14, true);
                context.Rule(box);
                context.Label(box, "For testing purposes only. You will not be charged for confirming this purchase.", 14);
                context.ActionButton(context.main, subscription ? "Subscribe" : "Buy", () => context.Commit(Answer.Buy), true, "Buy");
            }

            static void BuildPlay(IapFakeStoreSheet context) {
                var subscription = context.type is IapProductType.Subscription;
                var buy = subscription ? "Subscribe" : "1-tap buy";
                var header = Row(context.main);
                var title = context.Label(header, "Google Play", 17, true);
                title.style.flexGrow = 1;
                if (context.wide) context.CloseButton(header);
                context.Rule(context.main);
                var item = Row(context.main);
                var icon = new VisualElement { name = "Icon" };
                icon.AddToClassList("iap-icon");
                item.Add(icon);
                var texture = GameIcon();
                if (texture != null) icon.style.backgroundImage = Background.FromTexture2D(texture);
                else {
                    icon.style.backgroundColor = Hex(0x01875F);
                    var initial = context.Label(icon, Application.productName.Length > 0 ? Application.productName.Substring(0, 1).ToUpperInvariant() : "", 18);
                    initial.style.color = Color.white;
                }
                var names = new VisualElement();
                names.style.flexGrow = 1;
                names.style.flexShrink = 1;
                item.Add(names);
                context.Label(names, context.product.localizedTitle, 16);
                context.Label(names, Application.productName, 14, true);
                if (!subscription) {
                    var price = new VisualElement();
                    item.Add(price);
                    context.Label(price, context.product.localizedPriceString, 16);
                    context.Label(price, "+ tax", 12, true);
                } else {
                    context.Label(context.main, "Starting today  " + context.product.localizedPriceString, 14);
                    context.Label(context.main, "Cancel anytime in Subscriptions on Google Play", 13, true);
                }
                context.Rule(context.main);
                var payment = context.ActionButton(context.main, "", () => context.Open(true), name: "Payment Method");
                payment.style.flexDirection = FlexDirection.Row;
                payment.style.alignItems = Align.Center;
                var caption = context.Label(payment, testCards[context.card].Label, 14);
                caption.name = "Payment Caption";
                caption.style.flexGrow = 1;
                payment.Add(new IapStoreIcon(IapStoreMark.Next, context.colors.ChipInk));
                context.Rule(context.main);
                context.Label(context.main, subscription ? "This is a test subscription. You will not be charged." : "This is a test order, you will not be charged.", 14, true);
                context.Label(context.main, $"By tapping \"{buy}\", you agree to the Google Play Terms of Service, Privacy Notice. More", 14, true);
                context.ActionButton(context.main, buy, () => context.Commit(testCards[context.card].Answer), true, "Buy");

                static Texture2D GameIcon() {
#if UNITY_EDITOR
                    foreach (var icon in UnityEditor.PlayerSettings.GetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, UnityEditor.IconKind.Application)) {
                        if (icon != null) return icon;
                    }
#endif
                    return null;
                }
            }
        }

        private void Commit(Answer answer) {
            if (closing || resultLeft >= 0) return;
            resultAnswer = answer;
            resultLeft = answer is Answer.Buy ? ResultTime : ResultTime + 0.6f;
            feedback.Prepare();
            DrawResult();
        }

        private void DrawResult(bool animate = true) {
            var result = new VisualElement { name = "Result", focusable = true };
            result.AddToClassList("iap-result");
            sheet.Q<ScrollView>().Add(result);
            var (icon, tint, title, line) = resultAnswer switch {
                Answer.Buy when look.Apple => (IapStoreMark.Check, colors.Good, "Done", ""),
                Answer.Buy => (IapStoreMark.Check, colors.Good, type is IapProductType.Subscription ? "Subscribed" : "Payment successful", ""),
                Answer.Decline when look.Apple => (IapStoreMark.Close, colors.Bad, "Payment Declined", "Your payment method was declined."),
                Answer.Decline => (IapStoreMark.Close, colors.Bad, "Your transaction cannot be completed", testCards[1].Label),
                _ when look.Apple => (IapStoreMark.Clock, colors.Accent, "Request Sent", "The purchase finishes once it is answered."),
                _ => (IapStoreMark.Clock, colors.Accent, "Payment pending", "The purchase finishes once the payment goes through.")
            };
            var mark = new IapStoreIcon(icon, tint, 56) { name = "Result Mark" };
            result.Add(mark);
            Label(result, title, 17);
            if (line.Length > 0) Label(result, line, 13, true);
            if (animate) ChangePage(result);
            else {
                page.style.display = DisplayStyle.None;
                if (strip != null) strip.style.display = DisplayStyle.None;
                page = result;
                result.Focus();
            }
        }

        private void Open(bool methods) {
            choosingCards = methods;
            if (methods) {
                for (var i = 0; i < testCards.Length; i++) cards.Q<Button>("Card" + i).Q<IapStoreIcon>("Selected").style.visibility = card == i ? Visibility.Visible : Visibility.Hidden;
            } else main.Q<Label>("Payment Caption").text = testCards[card].Label;
            ChangePage(methods ? cards : main);
        }

        private void ChangePage(VisualElement target) {
            if (nextPage != null || page == target) return;
            target.style.display = DisplayStyle.None;
            target.style.opacity = 0;
            nextPage = target;
            pageClock = 0;
            root.Focus();
        }

        private void Cancel() {
            if (!closing && resultLeft < 0) Close(Answer.Cancel);
        }

        private void Update() {
            clock += Time.unscaledDeltaTime;
            if (!closing && !sheet.enabledSelf) {
                try {
                    sheet.SetEnabled(feedback.Ready);
                } catch (Exception exception) {
                    Debug.LogException(exception);
                    Close(Answer.Decline);
                }
            }
            if (!closing && nextPage != null) UpdatePage(Time.unscaledDeltaTime);
            if (followTheme && nextPage == null && Time.unscaledTime >= nextThemePoll) {
                nextThemePoll = Time.unscaledTime + 0.25f;
                var next = Look.Current;
                if (next.Dark != look.Dark || next.Apple != look.Apple) {
                    if (next.Apple != look.Apple) {
                        feedback.Dispose();
                        feedback = new IapStoreFeedback(gameObject, next.Apple);
                    }
                    look = next;
                    Build();
                }
            }
            if (resultLeft >= 0 && !closing) {
                resultLeft -= Time.unscaledDeltaTime;
                if (resultLeft < 0) Close(resultAnswer);
            }
            if (!closing) {
                Place(1 - Mathf.Pow(1 - Mathf.Clamp01(clock / OpenTime), 3));
                return;
            }
            var fall = Mathf.Clamp01(clock / CloseTime);
            Place(1 - fall * fall);
            if (fall >= 1) Destroy(gameObject);

        }

        internal void UpdatePage(float deltaTime) {
            var previous = pageClock;
            pageClock += deltaTime;
            if (pageClock < PageTime) {
                page.style.opacity = 1 - pageClock / PageTime;
                if (resultLeft >= 0 && strip != null) strip.style.opacity = page.style.opacity;
                return;
            }
            if (previous < PageTime) {
                // Keep the outgoing content until it is fully transparent.
                page.style.opacity = 0;
                page.style.display = DisplayStyle.None;
                if (resultLeft >= 0 && strip != null) strip.style.display = DisplayStyle.None;
                page = nextPage;
                page.style.display = DisplayStyle.Flex;
                if (page.name is "Result") {
                    if (resultAnswer is Answer.Buy) feedback.Play(IapStoreFeedback.Cue.Success);
                    else if (resultAnswer is Answer.Decline) feedback.Play(IapStoreFeedback.Cue.Error);
                }
            }
            page.style.opacity = Mathf.Clamp01((pageClock - PageTime) / PageTime);
            if (pageClock < PageTime * 2) return;
            nextPage = null;
            if (page.name is "Result") page.Focus();
            else (page.Q<Button>("Payment Method") ?? page.Q<Button>())?.Focus();
        }

        private void Place(float shown) {
            sheet.style.translate = new Translate(0, Length.Percent(110 * (1 - shown)));
            shade.style.backgroundColor = new Color(colors.Dim.r, colors.Dim.g, colors.Dim.b, colors.Dim.a * shown);
        }

        private void Close(Answer answer) {
            if (closing) return;
            closing = true;
            clock = 0;
            sheet.SetEnabled(false);
            // The next purchase can open while this sheet leaves.
            if (current == this) current = null;
            Send(answer);
        }

        private void Send(Answer answer) {
            var call = answered;
            answered = null;
            try {
                call?.Invoke(answer);
            } catch (Exception exception) {
                Debug.LogException(exception);
            }
        }

        private void OnDestroy() {
            if (current == this) current = null;
            feedback?.Dispose();
            if (panel) Destroy(panel);
            Send(Answer.Cancel);
        }

        private Label Label(VisualElement parent, string text, int size, bool muted = false) {
            var label = new Label(text);
            label.style.fontSize = size;
            label.style.color = muted ? colors.Muted : colors.Ink;
            parent.Add(label);
            return label;
        }

        private Button ActionButton(VisualElement parent, string text, Action clicked, bool primary = false, string name = null) {
            var button = new Button(() => {
                if (closing || resultLeft >= 0 || nextPage != null || !feedback.Ready) return;
                feedback.Play(IapStoreFeedback.Cue.Tap);
                clicked();
            }) { text = text, name = name };
            button.style.backgroundColor = primary ? colors.Accent : colors.Chip;
            button.style.unityFontStyleAndWeight = FontStyle.Normal;
            button.style.letterSpacing = 0;
            if (!look.Apple) {
                button.style.borderTopLeftRadius = button.style.borderTopRightRadius = button.style.borderBottomLeftRadius = button.style.borderBottomRightRadius = 4;
            }
            button.style.color = primary ? colors.OnAccent : colors.ChipInk;
            parent.Add(button);
            return button;
        }

        private void CloseButton(VisualElement parent) {
            var button = ActionButton(parent, "", Cancel, name: "Close");
            button.tooltip = "Close purchase sheet";
            button.style.width = button.style.height = 44;
            button.style.minWidth = 44;
            button.style.paddingLeft = button.style.paddingRight = 0;
            button.style.paddingTop = button.style.paddingBottom = 0;
            button.style.alignItems = Align.Center;
            button.style.justifyContent = Justify.Center;
            button.Add(new IapStoreIcon(IapStoreMark.Close, colors.ChipInk, 20));
        }

        private void Rule(VisualElement parent) {
            var rule = new VisualElement();
            rule.AddToClassList("iap-rule");
            rule.style.backgroundColor = colors.Rule;
            parent.Add(rule);
        }

        private static VisualElement Row(VisualElement parent) {
            var row = new VisualElement();
            row.AddToClassList("iap-row");
            parent.Add(row);
            return row;
        }

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern bool RiseOnIapDarkAppearance();
#endif

        private static Color Hex(int rgb) {
            return new Color((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f);
        }
    }
}