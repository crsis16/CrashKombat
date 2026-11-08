using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace CrashKombat.Characters.Tests
{
    public class CharacterActionEffectsTests
    {
        private GameObject root;
        private CharacterTuning tuning;
        private CharacterMachine machine;
        private CharacterActionEffects driver;
        private Animator charge, dust;
        private AnimatorController controller;
        private AnimationClip clip;

        [SetUp] public void Setup()
        {
            root = new GameObject("Action effects test");
            var actor = root.AddComponent<CharacterActor>();
            tuning = ScriptableObject.CreateInstance<CharacterTuning>();
            machine = new CharacterMachine(2, tuning, Vector2.zero);
            Set(actor, "tuning", tuning);
            typeof(CharacterActor).GetProperty("Machine").SetValue(actor, machine);
            clip = new AnimationClip { name = "Loop", frameRate = 30 };
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(SpriteRenderer), "m_Color.a"),
                AnimationCurve.Linear(0, 0, 1, 1));
            controller = new AnimatorController();
            controller.AddLayer("Base Layer");
            var state = controller.layers[0].stateMachine.AddState("Loop");
            state.motion = clip;
            controller.layers[0].stateMachine.defaultState = state;
            charge = MakeEffect("Charge");
            dust = MakeEffect("Dust");
            driver = root.AddComponent<CharacterActionEffects>();
            Set(driver, "actor", actor);
            Bind("chargeEffect", charge);
            Bind("dashDust", dust);
            Refresh();
        }

        private Animator MakeEffect(string name)
        {
            var child = new GameObject(name);
            child.transform.SetParent(root.transform);
            child.AddComponent<SpriteRenderer>();
            var animator = child.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            return animator;
        }

        private static void Set(object target, string name, object value) => target.GetType()
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(target, value);

        private void Bind(string field, Animator animator)
        {
            var binding = typeof(CharacterActionEffects).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(driver);
            Set(binding, "animator", animator);
            Set(binding, "spriteRenderer", animator.GetComponent<SpriteRenderer>());
        }
        private void Invoke(string method) => typeof(CharacterActionEffects)
            .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(driver, null);
        private void Refresh() => Invoke("LateUpdate");
        private void Press() => machine.Step(0, new[] { new CharacterInputEvent(CharacterButton.Attack, true, 0) }, 0);
        private void Charge() { Press(); machine.Step(.3f); Refresh(); }

        [Test] public void StatesSwitchEffectsAndInterruptHidesBoth()
        {
            Assert.IsFalse(charge.gameObject.activeSelf);
            Assert.IsFalse(dust.gameObject.activeSelf);
            Press(); Refresh();
            Assert.IsFalse(charge.gameObject.activeSelf, "Pending short-press decision must not show charge FX");
            machine.Step(.3f); Refresh();
            Assert.IsTrue(charge.gameObject.activeSelf);
            Assert.IsTrue(charge.GetComponent<SpriteRenderer>().flipX, "P2 mirrors right-facing artwork");
            machine.Step(0, new[] { new CharacterInputEvent(CharacterButton.Attack, false, .3) }, .3); Refresh();
            Assert.IsFalse(charge.gameObject.activeSelf);
            Assert.IsTrue(dust.gameObject.activeSelf);
            machine.ApplyReaction(CharacterState.Hit, Vector2.zero, .2f); Refresh();
            Assert.IsFalse(charge.gameObject.activeSelf);
            Assert.IsFalse(dust.gameObject.activeSelf);
        }

        [Test] public void SamplingAdvancesOnlyWithSimulationAndRestartsAfterReset()
        {
            Charge();
            machine.Step(.2f); Refresh();
            float alpha = charge.GetComponent<SpriteRenderer>().color.a;
            Assert.Greater(alpha, .1f);
            Refresh(); Refresh();
            Assert.AreEqual(alpha, charge.GetComponent<SpriteRenderer>().color.a, .001f, "Hitstop has no simulation advance");
            machine.Reset(Vector2.zero); Refresh();
            Assert.IsFalse(charge.gameObject.activeSelf);
            Charge();
            Assert.AreEqual(Mathf.InverseLerp(tuning.longPressThreshold / tuning.fullChargeTime, 1f, machine.Charge01),
                charge.GetComponent<SpriteRenderer>().color.a, .001f);
            driver.enabled = false;
            Invoke("OnDisable");
            Assert.IsFalse(charge.gameObject.activeSelf);
            Assert.AreEqual(1f, charge.speed);
            driver.enabled = true; Invoke("OnEnable"); Refresh();
            Assert.IsTrue(charge.gameObject.activeSelf);
        }

        [TestCase(.25f)]
        [TestCase(2f)]
        public void ChargeCompletesAtFullStrengthRegardlessOfClipLengthAndHoldsLastFrame(float clipLength)
        {
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(SpriteRenderer), "m_Color.a"),
                AnimationCurve.Linear(0, 0, clipLength, 1));
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            Press();
            machine.Step(0, null, tuning.longPressThreshold); Refresh();
            Assert.AreEqual(0f, charge.GetComponent<SpriteRenderer>().color.a, .001f);
            machine.Step(0, null, (tuning.longPressThreshold + tuning.fullChargeTime) / 2f); Refresh();
            Assert.AreEqual(.5f, charge.GetComponent<SpriteRenderer>().color.a, .001f);
            machine.Step(0, null, tuning.fullChargeTime); Refresh();
            Assert.AreEqual(1f, charge.GetComponent<SpriteRenderer>().color.a, .001f);
            machine.Step(0, null, tuning.fullChargeTime + 2f); Refresh();
            Assert.AreEqual(1f, charge.GetComponent<SpriteRenderer>().color.a, .001f);
            machine.Step(0, new[] { new CharacterInputEvent(CharacterButton.Attack, false, tuning.fullChargeTime + 2f) }, tuning.fullChargeTime + 2f);
            Refresh();
            Assert.AreEqual(CharacterState.Dashing, machine.State);
            Assert.IsFalse(charge.gameObject.activeSelf);
            Assert.IsTrue(dust.gameObject.activeSelf);
        }

        [Test] public void ReleaseBeforeFullChargeImmediatelyDashesAndDustKeepsLooping()
        {
            Charge();
            Assert.Less(charge.GetComponent<SpriteRenderer>().color.a, 1f);
            machine.Step(0, new[] { new CharacterInputEvent(CharacterButton.Attack, false, .3) }, .3); Refresh();
            Assert.AreEqual(CharacterState.Dashing, machine.State);
            Assert.IsFalse(charge.gameObject.activeSelf);
            Assert.IsTrue(dust.gameObject.activeSelf);
            machine.Step(.05f); Refresh();
            Assert.AreEqual(.05f, dust.GetComponent<SpriteRenderer>().color.a, .001f);
        }

        [TearDown] public void Teardown()
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(controller);
            Object.DestroyImmediate(clip);
            Object.DestroyImmediate(tuning);
        }
    }
}
