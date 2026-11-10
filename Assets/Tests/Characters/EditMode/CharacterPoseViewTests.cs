using System.Reflection;
using System.Collections.Generic;
using CrashKombat.Combat;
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
        private AnimationClip launchClip, downClip;

        private static void Invoke(CharacterPoseView target, string method) => typeof(CharacterPoseView)
            .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, null);

        private void Setup(int playerId)
        {
            root = new GameObject("Push pose test");
            var actor = root.AddComponent<CharacterActor>();
            tuning = ScriptableObject.CreateInstance<CharacterTuning>();
            tuning.longPressThreshold = .2f;
            tuning.pushStartup = .08f; tuning.pushActive = .1f; tuning.pushRecovery = .2f;
            tuning.pushCooldown = 0f;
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

        private void AddLaunchClips(int playerId, bool withDown = true)
        {
            animator.runtimeAnimatorController = null;
            launchClip = MakeClip("P" + playerId + "_BigLaunch", 0f, 1f);
            if (withDown) downClip = MakeClip("P" + playerId + "_Down", 0f, 1f);
            foreach (var clip in new[] { launchClip, downClip })
            {
                if (!clip) continue;
                var settings = AnimationUtility.GetAnimationClipSettings(clip);
                settings.loopTime = true;
                AnimationUtility.SetAnimationClipSettings(clip, settings);
            }
            animator.runtimeAnimatorController = controller;
            animator.Rebind();
            animator.Update(0f);
            Assert.IsTrue(animator.HasState(0, Animator.StringToHash("Base Layer.P" + playerId + "_BigLaunch")));
            Invoke(view, "Start");
        }

        [TestCase(1)]
        [TestCase(2)]
        public void BigLaunchPlaysOnceThenDownBouncesAndHoldsWithoutChangingBody(int playerId)
        {
            Setup(playerId); AddLaunchClips(playerId);
            var contacts = new List<int>();
            view.KnockdownLanded += contacts.Add;
            machine.ApplyReaction(CharacterState.KnockedDown, Vector2.right * 2f, 1.2f);
            Invoke(view, "LateUpdate");
            Assert.AreEqual(0f, renderer.color.a, .001f);
            machine.Step(.225f); Invoke(view, "LateUpdate");
            Assert.AreEqual(.5f, renderer.color.a, .001f);
            Assert.Greater(renderer.transform.localPosition.y, 0f);
            Assert.AreEqual(0f, renderer.transform.localEulerAngles.z, .001f, "Authored sprites must not receive an extra 90 degree turn");
            machine.Step(.225f); Invoke(view, "LateUpdate");
            Assert.AreEqual(Animator.StringToHash("Base Layer.P" + playerId + "_Down"),
                animator.GetCurrentAnimatorStateInfo(0).fullPathHash);
            Assert.AreEqual(.5f, renderer.color.a, .001f, "Skip Down's standing frames");
            Assert.AreEqual(-.2f, renderer.transform.localPosition.y, .001f);
            CollectionAssert.AreEqual(new[] { 0 }, contacts);
            machine.Step(.1f); Invoke(view, "LateUpdate");
            float firstBounce = renderer.transform.localPosition.y + .2f;
            Assert.AreEqual(.18f, firstBounce, .001f);
            float poseAtHitstop = renderer.color.a;
            Invoke(view, "LateUpdate"); Invoke(view, "LateUpdate");
            Assert.AreEqual(poseAtHitstop, renderer.color.a);
            CollectionAssert.AreEqual(new[] { 0 }, contacts, "No duplicate contact during hitstop");
            machine.Step(.1f); Invoke(view, "LateUpdate");
            CollectionAssert.AreEqual(new[] { 0, 1 }, contacts);
            machine.Step(.06f); Invoke(view, "LateUpdate");
            Assert.Less(renderer.transform.localPosition.y + .2f, firstBounce);
            machine.Step(.1f); Invoke(view, "LateUpdate");
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, contacts);
            Assert.AreEqual(-.2f, renderer.transform.localPosition.y, .001f);
            machine.Step(.3f); Invoke(view, "LateUpdate");
            Assert.AreEqual(1f, renderer.color.a, .001f, "Down holds its last frame even when clip Loop Time is enabled");
            Assert.AreEqual(0f, machine.Position.y);
            machine.Step(.2f); Invoke(view, "LateUpdate");
            Assert.AreEqual(CharacterState.Idle, machine.State);
            Assert.AreEqual(2f, machine.Position.x, .001f, "Presentation must preserve the original displacement");
            Assert.AreEqual(Vector3.zero, renderer.transform.localPosition);
        }

        [Test] public void ShortKnockdownFitsPresentationInsideExistingRecoveryAndContactsAreNotLost()
        {
            Setup(1); AddLaunchClips(1);
            var contacts = new List<int>(); view.KnockdownLanded += contacts.Add;
            machine.ApplyReaction(CharacterState.KnockedDown, Vector2.zero, .4f);
            Invoke(view, "LateUpdate");
            machine.Step(.39f); Invoke(view, "LateUpdate");
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, contacts, "Catch all crossed contacts in a slow rendered frame");
            Assert.AreEqual(1f, renderer.color.a, .001f);
            machine.Step(.02f); Invoke(view, "LateUpdate");
            Assert.AreEqual(CharacterState.Idle, machine.State);
        }

        [Test] public void MissingDownHoldsBigLaunchLastFrameInsteadOfLooping()
        {
            Setup(1); AddLaunchClips(1, false);
            machine.ApplyReaction(CharacterState.KnockedDown, Vector2.zero, 1.2f);
            machine.Step(.8f); Invoke(view, "LateUpdate");
            Assert.AreEqual(Animator.StringToHash("Base Layer.P1_BigLaunch"), animator.GetCurrentAnimatorStateInfo(0).fullPathHash);
            Assert.AreEqual(1f, renderer.color.a, .001f);
        }

        [TestCase(1)]
        [TestCase(2)]
        public void ExistingPlayerArtUsesDownContactFrameThenHoldsFinalSprite(int playerId)
        {
            Setup(playerId);
            string folder = "Assets/Art/Animations/Player" + playerId + "/";
            animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(folder + "Player " + playerId + ".controller");
            Assert.IsNotNull(animator.runtimeAnimatorController);
            var asset = AssetDatabase.LoadAssetAtPath<AnimationClip>(folder + "P" + playerId + "_Down.anim");
            var frames = AnimationUtility.GetObjectReferenceCurve(asset,
                EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite"));
            Assert.AreEqual(6, frames.Length);
            Invoke(view, "Start");
            machine.ApplyReaction(CharacterState.KnockedDown, Vector2.zero, 1.2f);
            machine.Step(.45f); Invoke(view, "LateUpdate");
            Assert.AreEqual(frames[3].value, renderer.sprite);
            machine.Step(.5f); Invoke(view, "LateUpdate");
            Assert.AreEqual(frames[5].value, renderer.sprite);
            Assert.AreEqual(0f, renderer.transform.localEulerAngles.z, .001f);
        }

        [Test] public void RingOutSuppressesGroundBounceAndResetClearsThePose()
        {
            Setup(1); AddLaunchClips(1);
            int contacts = 0; view.KnockdownLanded += _ => contacts++;
            machine.ApplyReaction(CharacterState.KnockedDown, Vector2.zero, 1.2f);
            machine.Step(.2f); Invoke(view, "LateUpdate");
            Assert.Greater(renderer.transform.localPosition.y, 0f);
            view.SetRingOutProgress(.1f, -1);
            machine.Step(.6f); Invoke(view, "LateUpdate");
            Assert.AreEqual(0, contacts);
            Assert.AreEqual(Vector3.zero, renderer.transform.localPosition);
            machine.Reset(Vector2.zero); view.ClearRingOut(); Invoke(view, "LateUpdate");
            Assert.AreEqual(.1f, renderer.color.a, .001f);
            machine.ApplyReaction(CharacterState.KnockedDown, Vector2.zero, 1.2f);
            machine.Step(.46f); Invoke(view, "LateUpdate");
            Assert.AreEqual(1, contacts);
        }

        [Test] public void LandingFeedbackUsesManualPoseReferenceAndDecaysAtEachContact()
        {
            Setup(1); AddLaunchClips(1);
            var feedback = root.AddComponent<CombatFeelFeedback>();
            feedback.enabled = false;
            typeof(CombatFeelFeedback).GetField("player1PoseView", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(feedback, view);
            feedback.enabled = true;
            // EditMode tests invoke lifecycle explicitly; ensure one subscription.
            var lifecycle = typeof(CombatFeelFeedback).GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic);
            lifecycle.Invoke(feedback, null);
            typeof(CombatFeelFeedback).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(feedback, null);
            var pending = typeof(CombatFeelFeedback).GetField("pendingLandingShake", BindingFlags.Instance | BindingFlags.NonPublic);
            machine.ApplyReaction(CharacterState.KnockedDown, Vector2.zero, 1.2f);
            Invoke(view, "LateUpdate");
            machine.Step(.45f); Invoke(view, "LateUpdate");
            Assert.AreEqual(1.25f, (float)pending.GetValue(feedback), .001f);
            pending.SetValue(feedback, 0f);
            machine.Step(.2f); Invoke(view, "LateUpdate");
            Assert.AreEqual(.5f, (float)pending.GetValue(feedback), .001f);
            lifecycle.Invoke(feedback, null);
            machine.Step(.12f); Invoke(view, "LateUpdate");
            Assert.AreEqual(0f, (float)pending.GetValue(feedback));
        }

        [TearDown] public void Teardown()
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(controller);
            Object.DestroyImmediate(pushClip);
            Object.DestroyImmediate(idleClip);
            if (launchClip) Object.DestroyImmediate(launchClip);
            if (downClip) Object.DestroyImmediate(downClip);
            Object.DestroyImmediate(tuning);
        }
    }
}
