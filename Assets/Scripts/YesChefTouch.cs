using System.Runtime.InteropServices;
using UnityEngine;

namespace YesChef
{
    public sealed partial class YesChefGame
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern int YesChefTouchHardware();
#endif
        static bool? touchHardware;
        static bool TouchHardware()
        {
            if (!touchHardware.HasValue)
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                touchHardware = YesChefTouchHardware() != 0;
#else
                touchHardware = Application.isMobilePlatform;
#endif
            }
            return touchHardware.Value;
        }

        const int NoFinger = int.MinValue;
        int moveFinger = NoFinger, runFinger = NoFinger;
        int padDirection = -1;
        float actionQueuedUntil = -1f, actionFlashUntil = -1f;
        const float ThumbTravel = 39f;
        Vector2 thumbOffset;
        static readonly Color Gold = new Color(1f, .78f, .36f);
        static readonly Color Ink = new Color(.055f, .07f, .095f, .96f);
        static readonly Color Rim = new Color(.23f, .29f, .37f, .95f);
        static readonly Color Mint = new Color(.47f, 1f, .72f);
        static readonly Color Coral = new Color(1f, .53f, .49f);
        static readonly Color Cool = new Color(.48f, .85f, 1f);
        static readonly string[] IngredientsShort = { "VEG", "CHEESE", "MEAT" };
        static readonly Color[] IngredientInk = { new Color(.49f, .90f, .48f), Gold, Coral };
        Texture2D roundDisc;
        readonly Texture2D[] padIcons = new Texture2D[8];
        GUIStyle touchLabel, touchFine, touchHeadline, touchModalBody, touchHint;
        internal bool CanChooseIngredient => player != null && Held == null &&
            Closest(player.transform.position, InteractionRadius) is FridgeStation;

        static Rect SafeView
        {
            get
            {
                Rect safe = Screen.safeArea;
                float scale = HudScale;
                return new Rect(safe.x / scale, (Screen.height - safe.yMax) / scale, safe.width / scale, safe.height / scale);
            }
        }

        static Rect PadBounds(Rect view) => new Rect(view.x + 18, view.yMax - 211, 192, 192);
        static Rect ActionBounds(Rect view) => new Rect(view.xMax - 123, view.yMax - 123, 104, 104);
        static Rect SprintBounds(Rect view) => new Rect(view.xMax - 230, view.yMax - 99, 94, 78);
        static Rect PauseBounds(Rect view) => new Rect(view.xMax - 124, view.y + 12, 108, 56);
        static Rect RushBounds(Rect view) => new Rect(view.xMax - 263, view.y + 12, 128, 56);
        static Rect PickBounds(Rect view, int i) => new Rect(view.xMax - 311 + 98 * i, view.yMax - 201, 92, 66);

        static Vector2 PointOnScreen(Touch touch) => new Vector2(touch.position.x, Screen.height - touch.position.y) / HudScale;

        Rect ModalBox(bool titleScreen, bool mobile)
        {
            Rect view = mobile ? SafeView : new Rect(0, 0, ViewWidth, ViewHeight);
            float width = Mathf.Min(mobile ? 760 : 720, view.width - 32);
            float height = Mathf.Min(mobile ? 540 : firstSession && Phase == GamePhase.Instructions ? 540 : 410, view.height - 32);
            float x = titleScreen && view.width > 1100 ? view.x + Mathf.Max(28, view.width * .06f) : view.center.x - width / 2;
            return new Rect(x, view.center.y - height / 2, width, height);
        }

        static Rect TouchMenuButton(Rect modal, bool secondary)
        {
            float width = (modal.width - 74f) * .5f;
            return new Rect(modal.x + 30f + (secondary ? width + 14f : 0f), modal.yMax - 112f, width, 88f);
        }

        bool HandleTouchModalInput()
        {
            Rect modal = ModalBox(Phase == GamePhase.Instructions && splashTexture != null, true);
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                if (touch.phase != TouchPhase.Began) continue;
                Vector2 point = PointOnScreen(touch);
                if (TouchMenuButton(modal, false).Contains(point))
                {
                    if (Phase == GamePhase.Paused) Resume(); else Begin();
                    return true;
                }
                if (TouchMenuButton(modal, true).Contains(point))
                {
                    if (Phase == GamePhase.Instructions) BeginPractice(); else ReturnToMenu();
                    return true;
                }
            }
            return false;
        }

        void ResetTouchInput()
        {
            moveFinger = runFinger = NoFinger;
            padDirection = -1;
            thumbOffset = Vector2.zero;
            actionQueuedUntil = actionFlashUntil = -1f;
            if (player != null) { player.MobileMove = Vector2.zero; player.MobileSprint = false; }
        }

        // One finger owns the V-pad; a second can sprint or operate action buttons.
        // Use a fixed dead zone and 8 sectors, with small hysteresis near sector boundaries.
        internal static int QuantizePad(Vector2 screenDelta, int previous)
        {
            if (screenDelta.sqrMagnitude < (previous < 0 ? 18f * 18f : 13f * 13f)) return -1;
            float sector = Mathf.Atan2(-screenDelta.y, screenDelta.x) * Mathf.Rad2Deg / 45f;
            if (previous >= 0 && Mathf.Abs(Mathf.DeltaAngle(previous * 45f, sector * 45f)) < 28f)
                return previous;
            return (Mathf.RoundToInt(sector) + 8) % 8;
        }

        static Vector2 SectorVector(int sector)
        {
            if (sector < 0) return Vector2.zero;
            float angle = sector * Mathf.PI / 4f;
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }

        void UpdateTouchInput()
        {
            Rect view = SafeView, pad = PadBounds(view);
            Vector2 thumbTarget = Vector2.zero;
            if (Input.touchCount == 0)
            {
                moveFinger = runFinger = NoFinger;
                padDirection = -1;
                UpdateThumb(Vector2.zero);
                player.MobileMove = Vector2.zero;
                player.MobileSprint = false;
                return;
            }
            bool moveSeen = false, runSeen = false;
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                int id = touch.fingerId;
                if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled)
                {
                    if (id == moveFinger) { moveFinger = NoFinger; padDirection = -1; }
                    if (id == runFinger) runFinger = NoFinger;
                    continue;
                }
                Vector2 point = PointOnScreen(touch);
                if (touch.phase == TouchPhase.Began)
                {
                    if (moveFinger == NoFinger && (point - pad.center).sqrMagnitude <= pad.width * pad.width * .25f)
                        moveFinger = id;
                    else if (runFinger == NoFinger && SprintBounds(view).Contains(point)) runFinger = id;
                    else if (ActionBounds(view).Contains(point))
                    {
                        actionFlashUntil = Time.unscaledTime + .13f;
                        if (CanChooseIngredient) player.Notify("Choose VEG, CHEESE, or MEAT above ACTION.");
                        else actionQueuedUntil = Time.unscaledTime + .16f;
                    }
                    else if (PauseBounds(view).Contains(point)) { Pause(); return; }
                    else if (RushBounds(view).Contains(point)) ActivateSpeedSupport();
                    else if (CanChooseIngredient)
                    {
                        for (int j = 0; j < 3; j++)
                            if (PickBounds(view, j).Contains(point)) { TryTakeFromFridge((IngredientType)j); break; }
                    }
                }
                if (id == moveFinger)
                {
                    moveSeen = true;
                    Vector2 drag = point - pad.center;
                    thumbTarget = Vector2.ClampMagnitude(drag, ThumbTravel);
                    padDirection = QuantizePad(drag, padDirection);
                }
                if (id == runFinger) runSeen = true;
            }
            if (!moveSeen) { moveFinger = NoFinger; padDirection = -1; }
            if (!runSeen) runFinger = NoFinger;
            UpdateThumb(thumbTarget);
            player.MobileMove = SectorVector(padDirection);
            player.MobileSprint = runSeen;
        }

        void UpdateThumb(Vector2 target)
        {
            // Input stops immediately; the visual knob springs home on release.
            thumbOffset = moveFinger == NoFinger ? Vector2.MoveTowards(thumbOffset, target, 620f * Time.unscaledDeltaTime) : target;
        }

        internal void ResolveBufferedTouchAction()
        {
            if (actionQueuedUntil < 0f) return;
            if (Closest(player.transform.position, InteractionRadius) != null || Time.unscaledTime >= actionQueuedUntil)
            {
                actionQueuedUntil = -1f;
                player.UseNearest();
            }
        }

        void EnsureTouchStyles()
        {
            if (roundDisc != null) return;
            touchLabel = new GUIStyle(centered) { fontSize = 22, fontStyle = FontStyle.Bold, wordWrap = false, clipping = TextClipping.Clip };
            touchHeadline = new GUIStyle(touchLabel) { fontSize = 24, alignment = TextAnchor.MiddleLeft };
            touchFine = new GUIStyle(touchLabel) { fontSize = 19 };
            touchModalBody = new GUIStyle(centered) { fontSize = 23 };
            touchHint = new GUIStyle(touchFine) { wordWrap = true };
            roundDisc = new Texture2D(128, 128, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[128 * 128];
            for (int y = 0; y < 128; y++)
                for (int x = 0; x < 128; x++)
                {
                    float distance = new Vector2(x - 63.5f, y - 63.5f).magnitude;
                    pixels[y * 128 + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(63.5f - distance)));
                }
            roundDisc.SetPixels32(pixels);
            roundDisc.Apply(false, true);
            for (int i = 0; i < padIcons.Length; i++)
            {
                Vector2 forward = SectorVector(i), across = new Vector2(-forward.y, forward.x);
                var icon = new Texture2D(32, 32, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                var bitmap = new Color32[32 * 32];
                for (int y = 0; y < 32; y++)
                    for (int x = 0; x < 32; x++)
                    {
                        Vector2 uv = new Vector2(x - 15.5f, y - 15.5f) / 16f;
                        float f = Vector2.Dot(uv, forward), a = Mathf.Abs(Vector2.Dot(uv, across));
                        float signed = Mathf.Min(f + .38f, .72f - f, (.72f - f) * .63f - a);
                        bitmap[y * 32 + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(signed * 12f + .5f)));
                    }
                icon.SetPixels32(bitmap);
                icon.Apply(false, true);
                padIcons[i] = icon;
            }
        }

        static void Block(Rect rect, Color color, Texture2D texture = null)
        {
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, texture != null ? texture : Texture2D.whiteTexture);
            GUI.color = previous;
        }

        static void InkLabel(Rect rect, string caption, GUIStyle style, Color color)
        {
            Color previous = GUI.contentColor;
            GUI.contentColor = color;
            GUI.Label(rect, caption, style);
            GUI.contentColor = previous;
        }

        static Rect Inner(Rect rect, float inset) => new Rect(rect.x + inset, rect.y + inset, rect.width - inset * 2f, rect.height - inset * 2f);

        void Plate(Rect rect, Color accent, string label, bool active = false)
        {
            Block(rect, active ? accent : Rim);
            Block(Inner(rect, 2), Ink);
            Block(new Rect(rect.x + 2, rect.yMax - 5, rect.width - 4, 3), accent);
            InkLabel(rect, label, touchLabel, accent);
        }

        void DrawTouchControls()
        {
            if (Phase != GamePhase.Playing) return;
            EnsureTouchStyles();
            Rect view = SafeView, pad = PadBounds(view);
            Block(pad, Rim, roundDisc);
            Block(Inner(pad, 4), Ink, roundDisc);
            Vector2 center = pad.center;
            for (int i = 0; i < 8; i++)
            {
                Vector2 unit = SectorVector(i);
                Vector2 at = center + new Vector2(unit.x, -unit.y) * 62f;
                float size = i % 2 == 0 ? 44f : 26f;
                Rect key = new Rect(at.x - size / 2f, at.y - size / 2f, size, size);
                Block(key, padDirection == i ? Gold : Rim, roundDisc);
                Block(Inner(key, i % 2 == 0 ? 8f : 3f), padDirection == i ? Ink : Cool, padIcons[i]);
            }
            var socket = new Rect(center.x - 37f, center.y - 37f, 74f, 74f);
            Block(socket, Rim, roundDisc);
            Block(Inner(socket, 3), Ink, roundDisc);
            Vector2 cap = center + thumbOffset;
            var thumb = new Rect(cap.x - 29f, cap.y - 29f, 58f, 58f);
            var shadow = thumb;
            shadow.y += 4f;
            Block(shadow, new Color(0f, 0f, 0f, .78f), roundDisc);
            bool dragging = moveFinger != NoFinger;
            Block(thumb, dragging ? Gold : Cool, roundDisc);
            Block(Inner(thumb, 4), new Color(.18f, .28f, .39f), roundDisc);
            for (int y = -1; y <= 1; y++)
                for (int x = -1; x <= 1; x++)
                    Block(new Rect(cap.x + x * 8 - 2, cap.y + y * 8 - 2, 4, 4), dragging ? Gold : Cool, roundDisc);
            Rect run = SprintBounds(view);
            if (player.MobileSprint) { Block(run, Cool); InkLabel(run, "RUN", touchLabel, Ink); }
            else Plate(run, Cool, "RUN");
            Rect action = ActionBounds(view);
            bool inRange = nearestStation != null;
            Color fill = inRange ? Gold : Rim;
            Block(action, fill, roundDisc);
            Block(Inner(action, 4), Time.unscaledTime < actionFlashUntil ? Gold : Ink, roundDisc);
            string actionText = nearestStation is CustomerWindow ? "SERVE" : nearestStation is FridgeStation && Held == null ? "PICK"
                : nearestStation is ChopStation ? (Held == null ? "TAKE" : "CHOP")
                : nearestStation is StoveStation ? (Held == null ? "TAKE" : "COOK") : "USE";
            InkLabel(action, actionText, touchLabel, Time.unscaledTime < actionFlashUntil ? Ink : inRange ? Gold : Color.white);
            if (CanChooseIngredient)
                for (int i = 0; i < 3; i++) Plate(PickBounds(view, i), IngredientInk[i], IngredientsShort[i], true);
        }

        void DrawMobileHud()
        {
            EnsureTouchStyles();
            Rect view = SafeView;
            int seconds = Mathf.CeilToInt(Remaining);
            Color timeColor = !practice && seconds <= 30 ? Coral : Gold;
            Rect clock = new Rect(view.x + 16, view.y + 12, 220, 62);
            Block(clock, Ink);
            InkLabel(new Rect(clock.x + 12, clock.y + 2, 202, 32),
                practice ? "PRACTICE" : (seconds / 60) + ":" + (seconds % 60).ToString("00") + " LEFT", touchHeadline, timeColor);
            InkLabel(new Rect(clock.x + 12, clock.y + 31, 202, 28), practice ? "SERVED  " + OrdersServed : "SCORE  " + Score + "   BEST  " + cachedBest, touchFine, scorePulse > 0 ? Gold : Color.white);
            string held = Held == null ? "HANDS FREE" : Held.DisplayName.ToUpperInvariant();
            var hand = new Rect(view.x + 248, view.y + 12, 210, 62);
            Plate(hand, Held == null ? Cool : IngredientInk[(int)Held.Type], held);
            if (combo > 0)
            {
                var comboRect = new Rect(hand.xMax + 10, hand.y + 4, 130, 52);
                Plate(comboRect, Gold, "COMBO x" + combo);
                Block(new Rect(comboRect.x, comboRect.yMax - 4, comboRect.width * Mathf.Clamp01(comboWindow / 12f), 4), Mint);
            }
            Plate(PauseBounds(view), Color.white, "PAUSE");
            Plate(RushBounds(view), SpeedSupportReady ? Gold : Rim,
                SpeedSupportReady ? "RUSH!" : speedSupportCooldown > 0 ? "RUSH " + Mathf.CeilToInt(speedSupportCooldown) : "RUSH");
            float gap = 8f, width = Mathf.Min(282f, (view.width - 56f) / 4f);
            float ticketX = view.center.x - (4 * width + 3 * gap) / 2f;
            for (int i = 0; i < Orders.Length; i++)
            {
                Order order = Orders[i];
                Rect ticket = new Rect(ticketX + i * (width + gap), view.y + 82, width, 82);
                bool match = Held != null && Held.Ready && order.Wants(Held.Type);
                Color accent = match ? Mint : order.Active && order.OpenFor > 32f ? Coral : Rim;
                Block(ticket, Ink);
                Block(new Rect(ticket.x, ticket.y, ticket.width, 3), accent);
                string award = order.AwardVisibleFor > 0 ? "  +" + order.LastAward : "";
                InkLabel(new Rect(ticket.x + 8, ticket.y + 4, ticket.width - 16, 30), "WINDOW " + (i + 1) + award, touchHeadline, match ? Mint : Gold);
                if (!order.Active)
                {
                    InkLabel(new Rect(ticket.x + 8, ticket.y + 35, width - 16, 38), "NEXT IN " + Mathf.CeilToInt(order.RespawnIn) + "s", touchFine, Cool);
                    continue;
                }
                float cellWidth = (width - 18) / order.Required.Count;
                for (int slot = 0; slot < order.Required.Count; slot++)
                {
                    int ingredient = (int)order.Required[slot];
                    Rect cell = new Rect(ticket.x + 8 + slot * cellWidth, ticket.y + 40, cellWidth - 3, 32);
                    Block(cell, order.Delivered[slot] ? new Color(.13f, .34f, .25f) : new Color(.16f, .20f, .26f));
                    InkLabel(cell, order.Delivered[slot] ? "OK" : IngredientsShort[ingredient], touchFine, order.Delivered[slot] ? Mint : IngredientInk[ingredient]);
                }
            }

            if (Phase != GamePhase.Playing) return;
            string context = nearestStation == null ? null : FormatPrompt(nearestStation.Prompt(this));
            var strip = new Rect(view.center.x - 322, view.yMax - 98, 584, 78);
            Block(strip, Ink);
            InkLabel(new Rect(strip.x + 6, strip.y + 3, strip.width - 12, 29),
                player.StatusText ?? context ?? "HERO KITCHEN", touchHint, player.StatusText != null ? Mint : Gold);
            InkLabel(new Rect(strip.x + 10, strip.y + 31, strip.width - 20, 42),
                FormatPrompt(dynamicHint), touchHint, Color.white);
        }
    }
}
