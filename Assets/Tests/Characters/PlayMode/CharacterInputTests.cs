#if UNITY_EDITOR
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace CrashKombat.Characters.Tests
{
    public class CharacterInputTests
    {
        private Keyboard keyboard;
        private CharacterInputSource p1,p2;
        private InputSettings originalSettings, testSettings;
        private readonly List<CharacterInputEvent> events = new List<CharacterInputEvent>();
        [SetUp] public void Setup()
        {
            originalSettings=InputSystem.settings;
            testSettings=Object.Instantiate(originalSettings);
            testSettings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            testSettings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings=testSettings;
            keyboard = InputSystem.AddDevice<Keyboard>();
            var asset = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/Input/CharacterControls.inputactions");
            p1 = new CharacterInputSource(asset,1,keyboard); p2 = new CharacterInputSource(asset,2,keyboard);
            p1.SetReceiving(true); p2.SetReceiving(true); InputSystem.Update();
        }
        [TearDown] public void Teardown()
        {
            p1?.Dispose(); p2?.Dispose(); if(keyboard!=null) InputSystem.RemoveDevice(keyboard);
            InputSystem.settings=originalSettings; if(testSettings) Object.Destroy(testSettings);
        }
        private void Keys(params Key[] keys) { InputSystem.QueueStateEvent(keyboard,new KeyboardState(keys)); InputSystem.Update(); }

        [Test] public void SharedKeyboardBindingsAreIndependent()
        {
            Keys(Key.A,Key.W,Key.RightArrow,Key.UpArrow);
            p1.DrainTo(events); Assert.AreEqual(2,events.Count); Assert.IsTrue(p1.LeftPressed); Assert.IsTrue(p1.AttackPressed); Assert.IsFalse(p1.RightPressed);
            p2.DrainTo(events); Assert.AreEqual(2,events.Count); Assert.IsTrue(p2.RightPressed); Assert.IsTrue(p2.AttackPressed); Assert.IsFalse(p2.LeftPressed);
        }
        [Test] public void RapidTapEdgesSurviveUntilSimulationDrains()
        {
            Keys(Key.W); Keys(); Keys(Key.W); Keys(); p1.DrainTo(events);
            Assert.AreEqual(4,events.Count); Assert.IsTrue(events[0].Pressed); Assert.IsFalse(events[1].Pressed);
            p1.DrainTo(events); Assert.IsEmpty(events);
        }
        [Test] public void HeldButtonDoesNotRepeat()
        { Keys(Key.W); p1.DrainTo(events); Assert.AreEqual(1,events.Count); Keys(Key.W); Keys(Key.W); p1.DrainTo(events); Assert.IsEmpty(events); }
        [Test] public void DisableDoesNotTurnIntoGameplayRelease()
        { Keys(Key.W); p1.DrainTo(events); p1.SetReceiving(false); p1.DrainTo(events); Assert.IsEmpty(events); }
        [Test] public void ReenableBlocksAlreadyHeldKeysUntilRelease()
        {
            Keys(Key.W,Key.A); p1.SetReceiving(false); p1.SetReceiving(true); InputSystem.Update();
            p1.DrainTo(events); Assert.IsEmpty(events);
            Keys(); p1.DrainTo(events); Assert.IsTrue(events.TrueForAll(e=>!e.Pressed));
            Keys(Key.W); p1.DrainTo(events); Assert.AreEqual(1,events.Count); Assert.IsTrue(events[0].Pressed);
        }
        [Test] public void ReleaseWhileDisabledDoesNotLeaveAttackBlocked()
        {
            Keys(Key.W); p1.SetReceiving(false); Keys(); p1.SetReceiving(true); InputSystem.Update();
            Keys(Key.W); p1.DrainTo(events); Assert.AreEqual(1,events.Count); Assert.IsTrue(events[0].Pressed);
        }
        [Test] public void OppositeDirectionsRemainAvailableForNeutralRule()
        { Keys(Key.A,Key.D); p1.DrainTo(events); Assert.AreEqual(2,events.Count); Assert.IsTrue(p1.LeftPressed&&p1.RightPressed); }

        [Test] public void AssignedGamepadsDoNotControlTheOtherPlayerAndAnalogStickWorks()
        {
            var first=InputSystem.AddDevice<Gamepad>(); var second=InputSystem.AddDevice<Gamepad>();
            try
            {
                p1.SetDevices(new InputDevice[]{first}); p2.SetDevices(new InputDevice[]{second});
                InputSystem.Update();
                InputSystem.QueueStateEvent(first,new GamepadState {leftStick=new Vector2(.9f,0)}.WithButton(GamepadButton.South));
                InputSystem.Update(); p1.DrainTo(events);
                Assert.IsTrue(events.Exists(e=>e.Button==CharacterButton.Right && e.Pressed));
                Assert.IsTrue(events.Exists(e=>e.Button==CharacterButton.Attack && e.Pressed));
                p2.DrainTo(events); Assert.IsEmpty(events);
                InputSystem.QueueStateEvent(second,new GamepadState().WithButton(GamepadButton.East));
                InputSystem.Update(); p2.DrainTo(events);
                Assert.IsTrue(events.Exists(e=>e.Button==CharacterButton.Backstep && e.Pressed));
                p1.DrainTo(events); Assert.IsEmpty(events);
            }
            finally { InputSystem.RemoveDevice(first); InputSystem.RemoveDevice(second); }
        }
    }
}

#endif
