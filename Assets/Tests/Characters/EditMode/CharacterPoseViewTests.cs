using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace CrashKombat.Characters.Tests
{
    public class CharacterPoseViewTests
    {
        private GameObject root;
        private CharacterTuning tuning;
        private CharacterMachine machine;
        private CharacterPoseView view;
        private SpriteRenderer renderer;
        private Animator animator;
        private AnimatorController controller;
        private AnimationClip pushClip, idleClip;

        private static void Invoke(CharacterPoseView target, string method) => typeof(CharacterPoseView)
            .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, null);

        private void Setup(int playerId)
        {
            root = new GameObject("Push pose test");
            var actor = root.AddComponent<CharacterActor>();
            tuning = ScriptableObject.CreateInstance<CharacterTuning>();
            tuning.longPressThreshold = .2f;
            tuning.pushStartup = .08f; tuning.pushActive = .1f; tuning.pushRecovery = .2f;
            tuning.actionCancelWindow = .06f;
            machine = new CharacterMachine(playerId, tuning, Vector2.zero);
            typeof(CharacterActor).GetProperty("Machine").SetValue(actor, machine);
            var pose = new GameObject("Pose");
            pose.transform.SetParent(root.transform);
            renderer = pose.AddComponent<SpriteRenderer>();
            animator = pose.AddComponent<Animator>();
            controller = new AnimatorController();
            controller.AddLayer("Base Layer");
            idleClip = MakeClip("P" + playerId + "_Idle", .1f, .1f);
            pushClip = MakeClip("P" + playerId + "_Push", 0f, 1f);
            animator.runtimeAnimatorController = controller;
            view = root.AddComponent<CharacterPoseView>();
            view.Configure(actor, pose.transform, null, null);
            Invoke(view, "Start");
        }

        private AnimationClip MakeClip(string name, float start, float end)
        {
            var clip = new AnimationClip { name = name };
            AnimationUtility.SetEditorCurve(clip,
                EditorCurveBinding.FloatCurve("", typeof(SpriteRenderer), "m_Color.a"),
                AnimationCurve.Linear(0, start, 1, end));
            var state = controller.layers[0].stateMachine.AddState(name);
            state.motion = clip;
            return clip;
        }

        private void PushAndContact()
        {
            machine.Step(0, new[] {
                new CharacterInputEvent(CharacterButton.Attack, true, 0),
                new CharacterInputEvent(CharacterButton.Attack, false, .05)
            }, .05);
            machine.Step(.1f);
            machine.ConfirmAttackContact();
        }

        [TestCase(1)]
        [TestCase(2)]
        public void ContactBeforeFirstRenderKeepsPushWhileParticlesPlayAndHitstopHoldsPose(int playerId)
        {
            Setup(playerId);
            // Combat can resolve before LateUpdate ever samples the Pushing state.
            PushAndContact();
            var fx = new GameObject("Hit particles");
            fx.transform.SetParent(root.transform);
            fx.AddComponent<ParticleSystem>().Play();
            Invoke(view, "LateUpdate");
            Assert.AreEqual(CharacterState.Recovering, machine.State);
            Assert.AreEqual("Push", CharacterPoseView.SelectAnimation(new CharacterSnapshot(machine)));
            Assert.AreEqual(Animator.StringToHash("Base Layer.P" + playerId + "_Push"),
                animator.GetCurrentAnimatorStateInfo(0).fullPathHash);
            float atContact = renderer.color.a;
            Assert.AreEqual(.1f / .38f, atContact, .001f);
            Invoke(view, "LateUpdate"); Invoke(view, "LateUpdate");
            Assert.AreEqual(atContact, renderer.color.a, .001f, "Hitstop must hold the same push frame");
            machine.Step(.1f); Invoke(view, "LateUpdate");
            Assert.Greater(renderer.color.a, atContact, "Push must continue through recovery");
            float remaining = machine.StateRemaining;
            machine.Step(remaining - .001f); Invoke(view, "LateUpdate");
            Assert.Greater(renderer.color.a, .99f);
            machine.Step(.002f); Invoke(view, "LateUpdate");
            Assert.AreEqual(CharacterState.Idle, machine.State);
            Assert.AreEqual(.1f, renderer.color.a, .001f);
        }

        [Test] public void BufferedAttackCancelsRecoveryWithoutWaitingForPushAnimation()
        {
            Setup(1); PushAndContact();
            machine.Step(.15f, new[] {
                new CharacterInputEvent(CharacterButton.Attack, true, .16),
                new CharacterInputEvent(CharacterButton.Attack, false, .17)
            }, .2);
            Assert.AreEqual(CharacterState.Pushing, machine.State);
            Assert.Less(machine.PushAnimationProgress, .1f, "New push starts at its own first frames");
            Invoke(view, "LateUpdate");
            Assert.Less(renderer.color.a, .1f);
        }

        [Test] public void ReactionAndResetDiscardPushRecoveryPose()
        {
            Setup(1); PushAndContact();
            machine.ApplyReaction(CharacterState.Hit, Vector2.zero, .25f);
            Assert.AreEqual(-1f, machine.PushAnimationProgress);
            Assert.AreEqual("SmallLaunch", CharacterPoseView.SelectAnimation(new CharacterSnapshot(machine)));
            machine.Reset(Vector2.zero); PushAndContact();
            machine.Reset(Vector2.zero); Invoke(view, "LateUpdate");
            Assert.AreEqual(-1f, machine.PushAnimationProgress);
            Assert.AreEqual(.1f, renderer.color.a, .001f);
        }

        [TearDown] public void Teardown()
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(controller);
            Object.DestroyImmediate(pushClip);
            Object.DestroyImmediate(idleClip);
            Object.DestroyImmediate(tuning);
        }
    }
}
