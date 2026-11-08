using System.Reflection;
using CrashKombat.Combat;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace CrashKombat.Characters.Tests
{
    public class GrappleAnimationFeedbackTests
    {
        private GameObject root;
        private CharacterTuning tuning;
        private CharacterActor first, second;
        private GrappleAnimationFeedback driver;
        private Animator animator;
        private SpriteRenderer sprite;
        private AnimatorController controller;
        private AnimationClip clip;

        private static void Set(object target, string name, object value) => target.GetType()
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        private void Invoke(string name) => typeof(GrappleAnimationFeedback)
            .GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(driver, null);
        private void Refresh() => Invoke("LateUpdate");
        private CharacterActor Actor(int id)
        {
            var child = new GameObject("Player " + id);
            child.transform.SetParent(root.transform);
            var actor = child.AddComponent<CharacterActor>();
            typeof(CharacterActor).GetProperty("Machine").SetValue(actor,
                new CharacterMachine(id, tuning, Vector2.zero));
            return actor;
        }

        [SetUp] public void Setup()
        {
            root = new GameObject("Shared grapple test");
            tuning = ScriptableObject.CreateInstance<CharacterTuning>();
            first = Actor(1); second = Actor(2);
            var owner = new GameObject("GrappleEffects");
            owner.transform.SetParent(root.transform);
            var effect = new GameObject("Animation");
            effect.transform.SetParent(owner.transform);
            sprite = effect.AddComponent<SpriteRenderer>();
            animator = effect.AddComponent<Animator>();
            clip = new AnimationClip { name = "GrapplePressure" };
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(SpriteRenderer), "m_Color.a"),
                AnimationCurve.Linear(0, 0, 1, 1));
            controller = new AnimatorController();
            controller.AddLayer("Base Layer");
            var state = controller.layers[0].stateMachine.AddState("GrapplePressure");
            state.motion = clip;
            controller.layers[0].stateMachine.defaultState = state;
            animator.runtimeAnimatorController = controller;
            driver = owner.AddComponent<GrappleAnimationFeedback>();
            Set(driver, "player1", first); Set(driver, "player2", second); Set(driver, "animator", animator);
            Refresh();
        }

        private void Enter()
        {
            first.Machine.EnterGrapple(); second.Machine.EnterGrapple(); Refresh();
        }
        private void Step(float dt)
        {
            first.Machine.Step(dt); second.Machine.Step(dt); Refresh();
        }

        [Test] public void RequiresBothPlayersAndFollowsTheirMidpointWithOffset()
        {
            Assert.IsFalse(animator.gameObject.activeSelf);
            first.Machine.EnterGrapple(); Refresh();
            Assert.IsFalse(animator.gameObject.activeSelf);
            first.transform.position = new Vector3(-2, 1, 0);
            second.transform.position = new Vector3(4, 3, 0);
            Set(driver, "positionOffset", new Vector3(0, 2, -1));
            second.Machine.EnterGrapple(); Refresh();
            Assert.IsTrue(animator.gameObject.activeSelf);
            Assert.AreEqual(new Vector3(1, 4, -1), animator.transform.position);
            second.transform.position += Vector3.right * 2; Refresh();
            Assert.AreEqual(new Vector3(2, 4, -1), animator.transform.position);
            first.Machine.ExitGrapple(); Refresh();
            Assert.IsFalse(animator.gameObject.activeSelf);
        }

        [Test] public void LoopsWithSimulationTimeHoldsDuringHitstopAndRestartsNextGrapple()
        {
            Set(driver, "playbackSpeed", 2f);
            Enter(); Step(.2f);
            Assert.AreEqual(.4f, sprite.color.a, .001f);
            Refresh(); Refresh();
            Assert.AreEqual(.4f, sprite.color.a, .001f, "No simulation advance means no animation advance");
            Step(.4f);
            Assert.AreEqual(.2f, sprite.color.a, .001f);
            first.Machine.ExitGrapple(); second.Machine.ExitGrapple(); Refresh();
            Enter();
            Assert.AreEqual(0f, sprite.color.a, .001f);
        }

        [Test] public void ResetMissingPlayerOrDisabledActorHidesTheEffect()
        {
            Enter(); first.Machine.Reset(Vector2.zero); Refresh();
            Assert.IsFalse(animator.gameObject.activeSelf);
            Enter(); first.enabled = false; Refresh();
            Assert.IsFalse(animator.gameObject.activeSelf);
            first.enabled = true; Enter();
            Set(driver, "player2", null); Refresh();
            Assert.IsFalse(animator.gameObject.activeSelf);
        }

        [Test] public void DisableRestoresAnimatorAndReenableCanPlayAgain()
        {
            Enter(); Step(.2f);
            driver.enabled = false; Invoke("OnDisable");
            Assert.IsFalse(animator.gameObject.activeSelf);
            Assert.AreEqual(1f, animator.speed);
            driver.enabled = true; Invoke("OnEnable"); Refresh();
            Assert.IsTrue(animator.gameObject.activeSelf);
            Assert.AreEqual(0f, sprite.color.a, .001f);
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
