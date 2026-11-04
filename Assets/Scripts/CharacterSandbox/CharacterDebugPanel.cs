using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using CrashKombat.Characters;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace CrashKombat.CharacterSandbox
{
    /// <summary>Standalone A sandbox: all combat reactions are explicit injections.</summary>
    public sealed class CharacterDebugPanel : MonoBehaviour
    {
        [SerializeField] private CharacterWorld world;
        [SerializeField] private InputActionAsset controls;
        private readonly Queue<string> history = new Queue<string>();
        private readonly List<InputActionReference> uiReferences = new List<InputActionReference>();
        private readonly List<(InputField field, System.Reflection.FieldInfo member)> parameterFields = new List<(InputField, System.Reflection.FieldInfo)>();
        private Text[] details, counts;
        private int[] taps;
        private bool[] inGrapple;
        private bool[] requests;
        private Text log, clock, parameterStatus;
        private RectTransform parameterPanel;
        private RectTransform parameterModal;
        private int parameterPlayer;
        private Font font;
        private InputActionAsset uiAsset;
        private bool logToConsole;
        public IReadOnlyCollection<string> History => history;
        public void Configure(CharacterWorld driver, InputActionAsset asset) { world = driver; controls = asset; }

        private void Start()
        {
            if (!world || world.Actors == null || world.Actors.Length != 2) return;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            uiAsset = Instantiate(controls);
            var canvasObject = new GameObject("Sandbox Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 0.5f;
            var root = (RectTransform)canvasObject.transform;
            var eventObject = new GameObject("Sandbox EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            eventObject.transform.SetParent(transform, false);
            var module = eventObject.GetComponent<InputSystemUIInputModule>();
            module.actionsAsset = uiAsset;
            module.point = Reference("DebugUI/Point"); module.leftClick = Reference("DebugUI/Click");
            module.scrollWheel = Reference("DebugUI/ScrollWheel");
            uiAsset.FindActionMap("DebugUI", true).Enable();

            details = new Text[2]; counts = new Text[2]; taps = new int[2]; inGrapple = new bool[2]; requests = new bool[2];
            for (int i = 0; i < 2; i++)
            {
                int player = i;
                var actor = world.Actors[i];
                var card = Panel(root, "Player " + (i + 1), .015f + .355f*i, .018f, .36f + .355f*i, .39f);
                var color = i == 0 ? new Color(.25f,.85f,.95f) : new Color(1,.6f,.32f);
                Label(card, "PLAYER " + (i + 1), 18, 12, 620, 36, 24, color);
                details[i] = Label(card, "", 18, 55, 625, 120, 16, Color.white);
                counts[i] = Label(card, "", 18, 180, 625, 32, 17, color);
                Button(card, "Hit", 18, 220, 110, () => Inject(player, CharacterState.Hit));
                Button(card, "Stagger", 138, 220, 110, () => Inject(player, CharacterState.Unbalanced));
                Button(card, "Down", 258, 220, 110, () => Inject(player, CharacterState.KnockedDown));
                Button(card, "Grapple", 378, 220, 110, () => { taps[player] = 0; inGrapple[player] = true; requests[player] = false; actor.EnterGrapple(); });
                Button(card, "Exit", 498, 220, 110, () => { requests[player] = false; actor.ExitGrapple(); });
                Button(card, "Approve retreat", 18, 268, 190, () => ResolveRetreat(player, true));
                Button(card, "Reject", 218, 268, 100, () => ResolveRetreat(player, false));
                Button(card, "Push -X", 328, 268, 135, () => actor.QueueGrappleMotion(Vector2.left * .3f));
                Button(card, "Push +X", 473, 268, 135, () => actor.QueueGrappleMotion(Vector2.right * .3f));
                Button(card, "Parameters", 18, 316, 190, () => OpenParameters(player));
                Button(card, "Toggle control", 218, 316, 190, () => actor.SetControlsEnabled(!actor.Machine.ControlsEnabled));
                Button(card, "Reset player", 418, 316, 190, () => { world.ResetPlayer(player); taps[player] = 0; inGrapple[player] = false; requests[player] = false; });
                actor.DebugEvent += Record;
                actor.GrappleAttackPressed += OnGrappleTap;
                actor.GrappleBackstepRequested += OnRetreatRequest;
            }
            var logCard = Panel(root, "Events", .725f, .018f, .985f, .39f);
            Label(logCard, "EVENT TRACE", 18, 14, 400, 30, 23, Color.white);
            clock = Label(logCard, "", 18, 46, 455, 28, 19, new Color(.5f,.9f,.8f));
            log = Label(logCard, "", 18, 82, 455, 210, 16, new Color(.66f,.75f,.85f));
            Button(logCard, "Pause / Resume", 18, 300, 190, () => world.SetPaused(!world.Paused));
            Button(logCard, "Step", 218, 300, 110, world.SingleStep);
            Button(logCard, "Reset", 338, 300, 135, ResetAll);
            Button(logCard, "0.25x", 18, 346, 70, () => world.SimulationSpeed = .25f);
            Button(logCard, "0.5x", 98, 346, 70, () => world.SimulationSpeed = .5f);
            Button(logCard, "1x", 178, 346, 70, () => world.SimulationSpeed = 1);
            Button(logCard, "Console", 258, 346, 120, () => { logToConsole = !logToConsole; Record("Console output: " + logToConsole); });
            Button(logCard, "Clear", 388, 346, 85, () => { history.Clear(); RefreshLog(); });
            BuildParameters(root);
            Record("Ready");
        }

        private InputActionReference Reference(string path)
        { var reference = InputActionReference.Create(uiAsset.FindAction(path, true)); uiReferences.Add(reference); return reference; }

        private void Update()
        {
            if (details == null) return;
            clock.text = (world.Paused ? "PAUSED" : "RUNNING") + $"    {world.SimulationSpeed:0.##}x";
            for (int i = 0; i < 2; i++)
            {
                var actor = world.Actors[i]; if (!actor || actor.Machine == null) continue;
                var s = actor.Snapshot;
                bool grappling = s.State == CharacterState.Grappling;
                if (grappling && !inGrapple[i]) taps[i] = 0;
                inGrapple[i] = grappling;
                var combat = world.GetCombatState(s.PlayerId);
                string balanceLine = combat == null ? "Balance 0 / 120" :
                    $"Balance {combat.Balance:0.#} / 120   {(combat.IsDangerous ? "DANGER" : "SAFE")}" +
                    (combat.IsProtected ? $"   Guard {combat.ProtectionRemaining:0.00}s" : "");
                details[i].text = $"{s.State}  /  {s.AttackPhase}   #{s.ActionId}    {(s.ControlsEnabled ? "ENABLED" : "LOCKED")}\n" +
                    $"X {s.Position.x,6:0.00}   V {s.Velocity.x,6:0.00}   Face {(s.Facing > 0 ? "+X" : "-X")}\n" +
                    $"Charge {s.Charge01:P0}   Strength {s.AttackStrength:0.00}   CD {s.BackstepCooldown:0.00}s\n{balanceLine}\n" +
                    $"Input L/R/A: {Bit(s.LeftHeld)}{Bit(s.RightHeld)}{Bit(s.AttackHeld)}   Raw: {Bit(actor.InputSource.LeftPressed)}{Bit(actor.InputSource.RightPressed)}{Bit(actor.InputSource.AttackPressed)}   Left {s.StateRemaining:0.00}s";
                if (s.State != CharacterState.Grappling) requests[i] = false;
                counts[i].text = $"Grapple taps {taps[i]} / {world.GrapplePressesToLaunch}   Retreat request: {(requests[i] ? "WAITING FOR B" : "none")}";
            }
        }

        private static string Bit(bool value) => value ? "1" : "0";
        private void OnGrappleTap(CharacterActor actor, double time)
        { int i = Array.IndexOf(world.Actors, actor); if (i >= 0) taps[i]++; Record($"P{actor.Machine.PlayerId} grapple press @ {time:0.000}"); }
        private void OnRetreatRequest(CharacterActor actor)
        { int i = Array.IndexOf(world.Actors, actor); if (i >= 0) requests[i] = true; Record($"P{actor.Machine.PlayerId} retreat requested; approve/reject below"); }
        public void Inject(int player, CharacterState state)
        {
            var actor = world.Actors[player]; var t = actor.Tuning;
            float seconds = state == CharacterState.KnockedDown ? t.knockdownDuration : state == CharacterState.Unbalanced ? t.debugUnbalancedDuration : t.debugHitDuration;
            actor.ApplyReaction(state, state == CharacterState.KnockedDown ? Vector2.zero : Vector2.left * actor.Machine.Facing * .6f, seconds);
        }
        private void ResolveRetreat(int player, bool approved)
        { world.Actors[player].ResolveGrappleBackstep(approved); requests[player] = false; }
        private void ResetAll()
        { world.ResetAll(); Array.Clear(taps, 0, taps.Length); Array.Clear(inGrapple, 0, inGrapple.Length); Array.Clear(requests, 0, requests.Length); Record("Both players reset"); }

        private void Record(string message)
        {
            history.Enqueue(message); while (history.Count > 100) history.Dequeue();
            if (logToConsole) Debug.Log("[Character Lab] " + message);
            RefreshLog();
        }
        private void RefreshLog()
        { if (log) log.text = string.Join("\n", history.Reverse().Take(10)); }

        private void BuildParameters(RectTransform root)
        {
            parameterModal = Panel(root, "Parameter modal blocker", 0, 0, 1, 1);
            parameterModal.GetComponent<Image>().color = new Color(0,0,0,.6f);
            parameterPanel = Panel(parameterModal, "Runtime parameters", .24f, .08f, .76f, .92f);
            Label(parameterPanel, "RUNTIME PARAMETERS", 24, 12, 800, 42, 28, Color.white);
            var fields = typeof(CharacterTuning).GetFields().Where(f => f.FieldType == typeof(float)).ToArray();
            for (int i = 0; i < fields.Length; i++)
            {
                float x = 24 + (i / 13) * 475, y = 112 + (i % 13) * 45;
                Label(parameterPanel, fields[i].Name, x, y, 310, 32, 18, Color.white);
                var go = new GameObject(fields[i].Name + " Input", typeof(RectTransform), typeof(Image), typeof(InputField));
                var rect = (RectTransform)go.transform; rect.SetParent(parameterPanel, false); Place(rect, x + 315, y, 130, 34);
                go.GetComponent<Image>().color = new Color(.16f,.22f,.3f);
                var field = go.GetComponent<InputField>();
                field.textComponent = Label(rect, "", 8, 1, 114, 32, 18, Color.white);
                field.contentType = InputField.ContentType.DecimalNumber;
                parameterFields.Add((field, fields[i]));
            }
            parameterStatus = Label(parameterPanel, "", 24, 720, 940, 36, 18, new Color(1,.7f,.4f));
            Button(parameterPanel, "Apply + validate", 24, 775, 240, ApplyParameters);
            Button(parameterPanel, "Close", 280, 775, 180, CloseParameters);
            parameterModal.gameObject.SetActive(false);
        }
        private bool wasPaused;
        private void OpenParameters(int player)
        {
            parameterPlayer = player; wasPaused = world.Paused; world.SetPaused(true);
            foreach (var item in parameterFields) item.field.text = ((float)item.member.GetValue(world.Actors[player].Tuning)).ToString("0.###", CultureInfo.InvariantCulture);
            parameterStatus.text = "Editing P" + (player + 1) + ". Apply resets this player's action and position.";
            parameterModal.gameObject.SetActive(true);
        }
        private void ApplyParameters()
        {
            var values = new float[parameterFields.Count];
            for (int i = 0; i < values.Length; i++)
            {
                if (!float.TryParse(parameterFields[i].field.text, NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]) || float.IsNaN(values[i]) || float.IsInfinity(values[i]))
                { parameterStatus.text = "Invalid number: " + parameterFields[i].member.Name; return; }
            }
            var actor = world.Actors[parameterPlayer];
            for (int i = 0; i < values.Length; i++) parameterFields[i].member.SetValue(actor.Tuning, values[i]);
            actor.Tuning.Validate(); actor.ResetCharacter();
            foreach (var item in parameterFields) item.field.text = ((float)item.member.GetValue(actor.Tuning)).ToString("0.###", CultureInfo.InvariantCulture);
            parameterStatus.text = "Applied to P" + (parameterPlayer + 1) + ". Asset unchanged.";
        }
        private void CloseParameters() { parameterModal.gameObject.SetActive(false); world.SetPaused(wasPaused); }

        private RectTransform Panel(RectTransform parent, string name, float x0, float y0, float x1, float y1)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)go.transform; rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(x0,y0); rect.anchorMax = new Vector2(x1,y1); rect.offsetMin = rect.offsetMax = Vector2.zero;
            go.GetComponent<Image>().color = new Color(.045f,.075f,.12f,.97f); return rect;
        }
        private static void Place(RectTransform rect, float x, float y, float width, float height)
        { rect.anchorMin = rect.anchorMax = new Vector2(0,1); rect.pivot = new Vector2(0,1); rect.anchoredPosition = new Vector2(x,-y); rect.sizeDelta = new Vector2(width,height); }
        private Text Label(RectTransform parent, string text, float x, float y, float width, float height, int size, Color color)
        {
            var go = new GameObject("Label", typeof(RectTransform), typeof(Text));
            var rect = (RectTransform)go.transform; rect.SetParent(parent,false); Place(rect,x,y,width,height);
            var label = go.GetComponent<Text>(); label.font = font; label.text = text; label.fontSize = size;
            label.color = color; label.raycastTarget = false; label.supportRichText = false;
            label.horizontalOverflow = HorizontalWrapMode.Wrap; label.verticalOverflow = VerticalWrapMode.Truncate;
            return label;
        }
        private void Button(RectTransform parent, string text, float x, float y, float width, UnityEngine.Events.UnityAction action)
        {
            var go = new GameObject(text, typeof(RectTransform), typeof(Image), typeof(Button));
            var rect = (RectTransform)go.transform; rect.SetParent(parent,false); Place(rect,x,y,width,38);
            go.GetComponent<Image>().color = new Color(.13f,.22f,.32f);
            var button = go.GetComponent<Button>(); button.onClick.AddListener(action);
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            var label = Label(rect,text,0,0,width,38,17,Color.white); label.alignment = TextAnchor.MiddleCenter;
        }
        private void OnDestroy()
        {
            if (world && world.Actors != null) foreach (var actor in world.Actors) if (actor)
            { actor.DebugEvent -= Record; actor.GrappleAttackPressed -= OnGrappleTap; actor.GrappleBackstepRequested -= OnRetreatRequest; }
            if (uiAsset) { uiAsset.Disable(); Destroy(uiAsset); }
            foreach (var reference in uiReferences) if (reference) Destroy(reference);
        }
    }
}
