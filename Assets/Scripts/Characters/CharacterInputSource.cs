using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace CrashKombat.Characters
{
    /// <summary>Owns a private action asset instance. Disable-generated cancels never become gameplay releases.</summary>
    public sealed class CharacterInputSource : IDisposable
    {
        private readonly InputActionAsset asset;
        private readonly InputActionMap map;
        private readonly List<CharacterInputEvent> pending = new List<CharacterInputEvent>();
        private readonly HashSet<CharacterButton> blockedUntilRelease = new HashSet<CharacterButton>();
        private readonly InputAction[] actions = new InputAction[4];
        private readonly Action<InputAction.CallbackContext>[] handlers = new Action<InputAction.CallbackContext>[4];
        private readonly Dictionary<CharacterButton, CharacterButton> activeMappings =
            new Dictionary<CharacterButton, CharacterButton>();
        private readonly HashSet<CharacterButton> itemPauseHeld = new HashSet<CharacterButton>();
        private readonly HashSet<CharacterButton> itemPauseReleased = new HashSet<CharacterButton>();
        private readonly HashSet<CharacterButton> itemPauseBlocked = new HashSet<CharacterButton>();
        private readonly Dictionary<CharacterButton, CharacterButton> itemPauseMappings =
            new Dictionary<CharacterButton, CharacterButton>();
        private bool receiving;
        private bool waterConfused;
        private bool itemUsePaused;

        public bool Receiving => receiving;
        public bool LeftPressed => PhysicalPressed(waterConfused ? actions[1] : actions[0]);
        public bool RightPressed => PhysicalPressed(waterConfused ? actions[2] : actions[1]);
        public bool AttackPressed => PhysicalPressed(waterConfused ? actions[0] : actions[2]);
        public bool BackstepPressed => PhysicalPressed(actions[3]);

        public void SetWaterConfused(bool value) => waterConfused = value;

        public CharacterInputSource(InputActionAsset template, int playerId, InputDevice device = null)
        {
            if (!template) throw new ArgumentNullException(nameof(template));
            asset = UnityEngine.Object.Instantiate(template);
            if (device != null) asset.devices = new[] { device };
            map = asset.FindActionMap("Player" + playerId, true);
            string[] names = { "Left", "Right", "Attack", "Backstep" };
            for (int i = 0; i < names.Length; i++)
            {
                int button = i;
                var action = map.FindAction(names[i], true);
                action.wantsInitialStateCheck = true;
                actions[i] = action;
                handlers[i] = context => Receive((CharacterButton)button, context);
                action.performed += handlers[i]; action.canceled += handlers[i];
            }
        }

        public void SetDevices(InputDevice[] devices)
        {
            bool wasReceiving = receiving;
            SetReceiving(false);
            asset.devices = devices;
            SetReceiving(wasReceiving);
        }

        private static bool PhysicalPressed(InputAction action)
        {
            foreach (var control in action.controls)
                if (control is ButtonControl button && button.isPressed) return true;
            return false;
        }

        private void Receive(CharacterButton button, InputAction.CallbackContext context)
        {
            bool pressed = context.action.IsPressed();
            if (itemUsePaused)
            {
                if (itemPauseHeld.Contains(button))
                {
                    if (!pressed) itemPauseReleased.Add(button);
                }
                else if (pressed)
                {
                    blockedUntilRelease.Add(button);
                    itemPauseBlocked.Add(button);
                }
                return;
            }
            if (!receiving) return;
            if (blockedUntilRelease.Contains(button))
            {
                if (!pressed)
                    blockedUntilRelease.Remove(button);
                return;
            }
            CharacterButton mappedButton = MapButton(button, pressed);
            pending.Add(new CharacterInputEvent(mappedButton, pressed, context.time));
        }

        private CharacterButton MapButton(CharacterButton button, bool pressed)
        {
            if (!pressed && activeMappings.TryGetValue(button, out CharacterButton previous))
            {
                activeMappings.Remove(button);
                return previous;
            }

            CharacterButton mapped = waterConfused ? button switch
            {
                CharacterButton.Left => CharacterButton.Attack,
                CharacterButton.Attack => CharacterButton.Right,
                CharacterButton.Right => CharacterButton.Left,
                _ => button
            } : button;

            if (pressed) activeMappings[button] = mapped;
            return mapped;
        }

        public void SetReceiving(bool enabled)
        {
            receiving = false; pending.Clear(); map.Disable(); blockedUntilRelease.Clear(); activeMappings.Clear();
            itemPauseHeld.Clear(); itemPauseReleased.Clear(); itemPauseBlocked.Clear(); itemPauseMappings.Clear(); itemUsePaused = false;
            if (!enabled) return;
            map.Enable();
            for (int i = 0; i < actions.Length; i++)
                if (PhysicalPressed(actions[i])) blockedUntilRelease.Add((CharacterButton)i);
            receiving = true;
        }

        public void BeginItemUsePause()
        {
            if (itemUsePaused) return;
            itemUsePaused = true;
            itemPauseHeld.Clear();
            itemPauseReleased.Clear();
            itemPauseBlocked.Clear();
            itemPauseMappings.Clear();
            pending.Clear();
            for (int i = 0; i < actions.Length; i++)
            {
                CharacterButton physical = (CharacterButton)i;
                if (!PhysicalPressed(actions[i])) continue;
                itemPauseHeld.Add(physical);
                itemPauseMappings[physical] = activeMappings.TryGetValue(physical, out CharacterButton mapped)
                    ? mapped : MapButton(physical, false);
            }
        }

        public void EndItemUsePause(double inputTime)
        {
            if (!itemUsePaused) return;
            itemUsePaused = false;
            pending.Clear();
            foreach (CharacterButton physical in itemPauseHeld)
            {
                bool stillPressed = PhysicalPressed(actions[(int)physical]);
                bool wasReleased = itemPauseReleased.Contains(physical);
                CharacterButton mapped = itemPauseMappings[physical];
                if (stillPressed && !wasReleased)
                {
                    activeMappings[physical] = mapped;
                    pending.Add(new CharacterInputEvent(mapped, true, inputTime));
                }
                else
                {
                    activeMappings.Remove(physical);
                    pending.Add(new CharacterInputEvent(mapped, false, inputTime));
                }
            }
            foreach (CharacterButton blocked in blockedUntilRelease)
                activeMappings.Remove(blocked);
            foreach (CharacterButton blocked in itemPauseBlocked)
                if (!PhysicalPressed(actions[(int)blocked])) blockedUntilRelease.Remove(blocked);
            itemPauseHeld.Clear();
            itemPauseReleased.Clear();
            itemPauseBlocked.Clear();
            itemPauseMappings.Clear();
        }

        public void DrainTo(List<CharacterInputEvent> target)
        {
            target.Clear(); target.AddRange(pending); pending.Clear();
        }

        public void Dispose()
        {
            receiving = false; pending.Clear(); map.Disable();
            for (int i = 0; i < actions.Length; i++)
            { actions[i].performed -= handlers[i]; actions[i].canceled -= handlers[i]; }
            if (Application.isPlaying) UnityEngine.Object.Destroy(asset);
            else UnityEngine.Object.DestroyImmediate(asset);
        }
    }
}
