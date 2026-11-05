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
        private bool receiving;

        public bool Receiving => receiving;
        public bool LeftPressed => PhysicalPressed(actions[0]);
        public bool RightPressed => PhysicalPressed(actions[1]);
        public bool AttackPressed => PhysicalPressed(actions[2]);
        public bool BackstepPressed => PhysicalPressed(actions[3]);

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
            if (!receiving) return;
            bool pressed = context.action.IsPressed();
            if (blockedUntilRelease.Contains(button))
            {
                if (!pressed)
                {
                    blockedUntilRelease.Remove(button);
                    pending.Add(new CharacterInputEvent(button, false, context.time));
                }
                return;
            }
            pending.Add(new CharacterInputEvent(button, pressed, context.time));
        }

        public void SetReceiving(bool enabled)
        {
            receiving = false; pending.Clear(); map.Disable(); blockedUntilRelease.Clear();
            if (!enabled) return;
            map.Enable();
            for (int i = 0; i < actions.Length; i++)
                if (PhysicalPressed(actions[i])) blockedUntilRelease.Add((CharacterButton)i);
            receiving = true;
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
