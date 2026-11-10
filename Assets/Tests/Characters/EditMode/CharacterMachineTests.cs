using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace CrashKombat.Characters.Tests
{
    public class CharacterMachineTests
    {
        private CharacterTuning tuning;
        private CharacterMachine machine;
        private static CharacterInputEvent E(CharacterButton button, bool down, double time) => new CharacterInputEvent(button,down,time);
        [SetUp] public void Setup()
        {
            // Explicit fixture values keep timing/geometry regression tests independent of playtest tuning.
            tuning = ScriptableObject.CreateInstance<CharacterTuning>();
            tuning.longPressThreshold=.2f; tuning.fullChargeTime=1f;
            tuning.pushStartup=.08f; tuning.pushActive=.1f; tuning.pushRecovery=.2f;
            tuning.pushCooldown=0f;
            tuning.dashMinDistance=2f; tuning.dashMaxDistance=6f;
            tuning.dashMinDuration=.25f; tuning.dashMaxDuration=.5f; tuning.dashRecovery=.2f;
            tuning.dashBrakeDuration=.12f;
            tuning.doubleTapWindow=.25f; tuning.backstepDistance=1.2f;
            tuning.backstepDuration=.15f; tuning.backstepRecovery=.15f; tuning.backstepCooldown=1f;
            machine = new CharacterMachine(1,tuning,Vector2.zero);
        }
        [TearDown] public void Teardown() => Object.DestroyImmediate(tuning);
        private void Input(double now, params CharacterInputEvent[] events) => machine.Step(0,events,now);
        private void Advance(float seconds) => machine.Step(seconds);
        private void Charge(double start = 0) { Input(start,E(CharacterButton.Attack,true,start)); Advance(.3f); }
        private void Dash(float charge)
        { Input(0,E(CharacterButton.Attack,true,0)); Input(charge,E(CharacterButton.Attack,false,charge)); }
        private void Retreat(double start)
        { Input(start+.1,E(CharacterButton.Left,true,start),E(CharacterButton.Left,false,start+.05),E(CharacterButton.Left,true,start+.1)); }

        [TestCase(1d)]
        [TestCase(5d)]
        [TestCase(20d)]
        public void OverchargeReleaseMovesDuringTheSameSimulationStep(double heldSeconds)
        {
            Input(0, E(CharacterButton.Attack, true, 0));
            machine.Step(.02f, null, heldSeconds);
            Assert.AreEqual(CharacterState.Charging, machine.State);
            Assert.AreEqual(1f, machine.Charge01);
            Vector2 before = machine.Position;
            machine.Step(.02f, new[] { E(CharacterButton.Attack, false, heldSeconds) }, heldSeconds + .005);
            Assert.AreEqual(CharacterState.Dashing, machine.State);
            Assert.Greater(machine.Position.x, before.x, "Release must move this step without waiting for an animation");
            Assert.AreEqual(tuning.dashMaxDistance / tuning.dashMaxDuration * .02f,
                machine.Position.x - before.x, .0001f);
        }

        [Test] public void ShortTapHasOneAttackAndThreePhases()
        {
            int started=0,ended=0; machine.AttackStarted += _ => started++; machine.AttackEnded += _ => ended++;
            Input(.1,E(CharacterButton.Attack,true,0),E(CharacterButton.Attack,false,.1));
            Assert.AreEqual(CharacterState.Pushing,machine.State); Assert.AreEqual(AttackPhase.Startup,machine.Phase);
            Advance(.09f); Assert.AreEqual(AttackPhase.Active,machine.Phase);
            Advance(.1f); Assert.AreEqual(AttackPhase.Recovery,machine.Phase);
            Advance(.2f); Assert.AreEqual(CharacterState.Idle,machine.State);
            Assert.AreEqual(1,started); Assert.AreEqual(1,ended); Assert.AreEqual(0,machine.ActionId);
        }
        [Test] public void TapWhoseEdgesShareTimestampIsNotLost()
        { Input(0,E(CharacterButton.Attack,true,0),E(CharacterButton.Attack,false,0)); Assert.AreEqual(CharacterState.Pushing,machine.State); }

        [TestCase(false)]
        [TestCase(true)]
        public void PushCooldownAddsShortGapAfterWhiffOrContact(bool contact)
        {
            tuning.pushCooldown = .12f;
            int started = 0;
            machine.AttackStarted += _ => started++;
            Input(0, E(CharacterButton.Attack,true,0), E(CharacterButton.Attack,false,0));
            Assert.AreEqual(.5f, machine.PushCooldownRemaining, .0001f);
            Advance(.1f);
            if (contact) machine.ConfirmAttackContact();
            Advance(.28f);
            Assert.AreEqual(CharacterState.Idle, machine.State);
            Assert.AreEqual(.12f, machine.PushCooldownRemaining, .0001f);

            Input(.4, E(CharacterButton.Attack,true,.39), E(CharacterButton.Attack,false,.4));
            Assert.AreEqual(CharacterState.Idle, machine.State);
            Assert.AreEqual(0, machine.ActionId);
            Assert.AreEqual(1, started);
            Advance(.121f);
            Assert.AreEqual(CharacterState.Idle, machine.State, "Rejected taps must not fire later");
            Input(.52, E(CharacterButton.Attack,true,.51), E(CharacterButton.Attack,false,.52));
            Assert.AreEqual(CharacterState.Pushing, machine.State);
            Assert.AreEqual(2, started);
        }

        [Test] public void BufferedShortTapCannotCancelRecoveryOrBypassPushCooldown()
        {
            tuning.pushCooldown = .12f;
            tuning.actionCancelWindow = .06f;
            Input(0, E(CharacterButton.Attack,true,0), E(CharacterButton.Attack,false,0));
            Advance(.28f);
            Input(.30, E(CharacterButton.Attack,true,.29), E(CharacterButton.Attack,false,.30));
            Advance(.05f);
            Assert.AreEqual(CharacterState.Pushing, machine.State);
            Assert.AreEqual(1, machine.ActionId);
            Advance(.05f);
            Assert.AreEqual(CharacterState.Idle, machine.State);
            Advance(.13f);
            Assert.AreEqual(CharacterState.Idle, machine.State);
        }

        [Test] public void PushCooldownCannotBeSpentByInputTimestampsOrClearedByFocusLoss()
        {
            tuning.pushCooldown = .12f;
            Input(0, E(CharacterButton.Attack,true,0), E(CharacterButton.Attack,false,0));
            Advance(.38f);
            for (int i = 1; i <= 5; i++)
                Input(i, E(CharacterButton.Attack,true,i), E(CharacterButton.Attack,false,i));
            machine.ClearInput();
            Assert.AreEqual(.12f, machine.PushCooldownRemaining, .0001f);
            Assert.AreEqual(CharacterState.Idle, machine.State);
            machine.Reset(Vector2.zero);
            Assert.AreEqual(0f, machine.PushCooldownRemaining);
            Input(6, E(CharacterButton.Attack,true,6), E(CharacterButton.Attack,false,6));
            Assert.AreEqual(CharacterState.Pushing, machine.State);
        }

        [Test] public void PushCooldownAllowsMovementAndBackstep()
        {
            tuning.pushCooldown = .12f;
            Input(0, E(CharacterButton.Attack,true,0), E(CharacterButton.Attack,false,0));
            Advance(.38f);
            Input(.39, E(CharacterButton.Right,true,.39));
            Advance(.02f);
            Assert.AreEqual(CharacterState.Moving, machine.State);
            Assert.Greater(machine.Position.x, 0f);
            Assert.Greater(machine.PushCooldownRemaining, 0f);
            Input(.42, E(CharacterButton.Backstep,true,.42));
            Assert.AreEqual(CharacterState.Backstepping, machine.State);
        }

        [Test] public void PushCooldownAllowsBufferedChargeAndDash()
        {
            tuning.pushCooldown = .12f;
            Input(0, E(CharacterButton.Attack,true,0), E(CharacterButton.Attack,false,0));
            Advance(.33f);
            Input(.33, E(CharacterButton.Attack,true,.33));
            Assert.AreEqual(CharacterState.AttackPending, machine.State);
            Input(.54, E(CharacterButton.Attack,false,.54));
            Assert.Greater(machine.PushCooldownRemaining, 0f);
            Assert.AreEqual(CharacterState.Dashing, machine.State);
        }

        [Test] public void PushCooldownPersistsThroughHitAndDoesNotBlockGrapplePresses()
        {
            tuning.pushCooldown = .12f;
            Input(0, E(CharacterButton.Attack,true,0), E(CharacterButton.Attack,false,0));
            machine.ApplyReaction(CharacterState.Hit, Vector2.zero, .1f);
            Advance(.1f);
            Assert.AreEqual(.4f, machine.PushCooldownRemaining, .0001f);
            machine.EnterGrapple();
            int presses = 0;
            machine.GrappleAttackPressed += _ => presses++;
            Input(.11, E(CharacterButton.Attack,true,.11));
            Assert.AreEqual(1, presses);
            Assert.AreEqual(CharacterState.Grappling, machine.State);
        }
        [TestCase(.199,CharacterState.Pushing)]
        [TestCase(.2,CharacterState.Dashing)]
        [TestCase(1.2,CharacterState.Dashing)]
        public void ShortReleasePushesAndLongReleaseDashes(double release, CharacterState expected)
        { Input(release,E(CharacterButton.Attack,true,0),E(CharacterButton.Attack,false,release)); Assert.AreEqual(expected,machine.State); }
        [Test] public void AttackImmediatelyStopsMovementAndWinsSameTimeDirection()
        {
            Input(0,E(CharacterButton.Right,true,0),E(CharacterButton.Attack,true,0)); Advance(.1f);
            Assert.AreEqual(Vector2.zero,machine.Position); Assert.AreEqual(CharacterState.AttackPending,machine.State);
            Advance(2); Assert.AreEqual(CharacterState.Charging,machine.State); Assert.AreEqual(1,machine.Charge01);
        }
        [Test] public void GrappleExitCanResumeMovementThatRemainsHeld()
        {
            machine.Step(0,new[]{E(CharacterButton.Right,true,0)},0);
            machine.EnterGrapple();
            machine.ExitGrapple();
            machine.SynchronizeMovement(false,true);
            machine.Step(.1f);

            Assert.AreEqual(CharacterState.Moving,machine.State);
            Assert.Greater(machine.Position.x,0f);
        }
        [Test] public void OrdinaryHitUsesSmallLaunchAnimationInsteadOfDown()
        {
            machine.ApplyReaction(CharacterState.Hit,Vector2.zero,.25f);
            Assert.AreEqual("SmallLaunch",CharacterPoseView.SelectAnimation(new CharacterSnapshot(machine)));
        }
        [Test] public void BigLaunchAnimationRequiresKnockedDownState()
        {
            machine.ApplyReaction(CharacterState.KnockedDown,Vector2.zero,1.2f);
            Assert.AreEqual("BigLaunch",CharacterPoseView.SelectAnimation(new CharacterSnapshot(machine)));
        }

        [Test] public void KnockdownCanHoldItsFinalPoseAfterTheActionCompletes()
        {
            machine.ApplyReaction(CharacterState.KnockedDown,Vector2.right,1.2f);
            machine.HoldKnockdownAtEnd();

            Advance(1.3f);
            Assert.AreEqual(CharacterState.KnockedDown,machine.State);
            Assert.IsTrue(machine.IsHoldingKnockdownPose);
            Assert.AreEqual(0f,machine.StateRemaining,.001f);

            Vector2 heldPosition = machine.Position;
            Advance(.2f);
            machine.SetControlsEnabled(false);
            Assert.AreEqual(heldPosition,machine.Position);
            Assert.AreEqual(CharacterState.KnockedDown,machine.State);

            machine.Reset(Vector2.zero);
            Assert.IsFalse(machine.IsHoldingKnockdownPose);
            Assert.AreEqual(CharacterState.Idle,machine.State);

            machine.ForceHoldKnockdownPose();
            Assert.AreEqual(CharacterState.KnockedDown,machine.State);
            Assert.IsTrue(machine.IsHoldingKnockdownPose);
            Advance(.2f);
            Assert.AreEqual(CharacterState.KnockedDown,machine.State);
        }
        [Test] public void LongAttackReleaseDashesWithoutForwardPress()
        {
            Input(0,E(CharacterButton.Right,true,0),E(CharacterButton.Attack,true,0)); Advance(.4f);
            Assert.AreEqual(CharacterState.Charging,machine.State);
            Input(.5,E(CharacterButton.Attack,false,.5));
            Assert.AreEqual(CharacterState.Dashing,machine.State); Assert.AreEqual(.5f,machine.AttackStrength,.0001);
        }
        [Test] public void ForwardPressAndAttackReleaseStillDash()
        {
            Charge(); Input(.4,E(CharacterButton.Right,true,.4),E(CharacterButton.Attack,false,.4));
            Assert.AreEqual(CharacterState.Dashing,machine.State); Assert.AreNotEqual(0,machine.ActionId);
        }
        [Test] public void BothDirectionsAreNeutralAndSuppressDashAndRetreat()
        {
            Input(0,E(CharacterButton.Left,true,0),E(CharacterButton.Right,true,0)); Advance(.1f);
            Assert.AreEqual(0,machine.Position.x); Assert.AreEqual(CharacterState.Idle,machine.State);
            Input(.2,E(CharacterButton.Attack,true,.2)); Advance(.3f);
            Input(.6,E(CharacterButton.Left,false,.5),E(CharacterButton.Left,true,.6));
            Assert.AreEqual(CharacterState.Charging,machine.State);
        }
        [TestCase(.2f,2.8f)] [TestCase(1f,6f)]
        public void DashDistanceIsIndependentOfStepSize(float charge, float expected)
        {
            foreach (float step in new[]{.01f,.02f,.05f})
            {
                machine = new CharacterMachine(1,tuning,Vector2.zero); Dash(charge);
                Input(charge+.01,E(CharacterButton.Right,false,charge+.01),E(CharacterButton.Attack,false,charge+.01));
                for(int i=0;i<100;i++) Advance(step);
                Assert.AreEqual(expected,machine.Position.x,.0001f); Assert.AreEqual(CharacterState.Idle,machine.State);
            }
        }
        [Test] public void DashAbortBrakesWithoutReversingOrCreatingRetreatTap()
        {
            Dash(1); Advance(.1f);
            Input(1.1,E(CharacterButton.Right,false,1.1),E(CharacterButton.Left,true,1.1));
            Assert.AreEqual(CharacterState.Recovering,machine.State); float before=machine.Position.x;
            Input(1.15,E(CharacterButton.Left,false,1.15)); Advance(.4f);
            Assert.AreEqual(before + 12*.12f/2,machine.Position.x,.0001f);
            Input(1.2,E(CharacterButton.Left,true,1.2));
            Assert.AreEqual(CharacterState.Moving,machine.State); Assert.AreEqual(0,machine.BackstepCooldown);
        }
        [TestCase(.25,true)] [TestCase(.251,false)]
        public void DoubleTapWindowUsesEventTimes(double interval,bool accepted)
        {
            Input(interval,E(CharacterButton.Left,true,0),E(CharacterButton.Left,false,.01),E(CharacterButton.Left,true,interval));
            Assert.AreEqual(accepted ? CharacterState.Backstepping : CharacterState.Moving,machine.State);
        }
        [Test] public void HoldingBackDoesNotRepeatRetreat()
        { Input(0,E(CharacterButton.Left,true,0)); Advance(2); Assert.AreEqual(CharacterState.Moving,machine.State); Assert.AreEqual(0,machine.BackstepCooldown); }
        [Test] public void RetreatCancelsChargeAndReleaseDoesNotPush()
        {
            Charge(); Retreat(.31); Assert.AreEqual(CharacterState.Backstepping,machine.State);
            Input(.5,E(CharacterButton.Attack,false,.5),E(CharacterButton.Left,false,.5)); Advance(.5f);
            Assert.AreEqual(CharacterState.Idle,machine.State); Assert.AreEqual(0,machine.ActionId);
            Assert.AreEqual(-1.2f,machine.Position.x,.0001f);
        }
        [Test] public void CooldownDoubleTapOnlyMovesNormally()
        {
            Retreat(0); Input(.12,E(CharacterButton.Left,false,.12)); Advance(.31f);
            Retreat(.5); Assert.AreEqual(CharacterState.Moving,machine.State);
            Assert.Greater(machine.BackstepCooldown,0);
        }
        [Test] public void CooldownDoubleTapDoesNotMoveWhileCharging()
        {
            Retreat(0); Input(.12,E(CharacterButton.Left,false,.12)); Advance(.31f);
            Charge(.4); float x=machine.Position.x; Retreat(.71); Advance(.02f);
            Assert.AreEqual(CharacterState.Charging,machine.State); Assert.AreEqual(x,machine.Position.x);
        }
        [Test] public void HitCancelsChargeAndLateReleaseCannotPush()
        {
            Charge(); machine.ApplyReaction(CharacterState.Hit,Vector2.left,.25f);
            Input(.4,E(CharacterButton.Attack,false,.4)); Advance(.3f);
            Assert.AreEqual(CharacterState.Idle,machine.State); Assert.AreEqual(-1,machine.Position.x,.0001f);
            Assert.AreEqual(0,machine.ActionId);
        }
        [Test] public void AttackBufferedTooEarlyExpiresDuringRecovery()
        {
            machine.ApplyReaction(CharacterState.Hit,Vector2.zero,.25f);
            Input(.1,E(CharacterButton.Attack,true,.1)); Advance(.3f);
            Input(.5,E(CharacterButton.Attack,false,.5)); Assert.AreEqual(CharacterState.Idle,machine.State);
        }
        [Test] public void AttackPressedAndReleasedNearRecoveryEndUsesBuffer()
        {
            machine.ApplyReaction(CharacterState.Hit,Vector2.zero,.25f);
            Advance(.20f);
            Input(.20,E(CharacterButton.Attack,true,.20));
            Input(.21,E(CharacterButton.Attack,false,.21));
            Advance(.05f);
            Assert.AreEqual(CharacterState.Pushing,machine.State);
        }
        [Test] public void PushCanCancelIntoAttackDuringConfiguredTailWindow()
        {
            tuning.actionCancelWindow=.06f;
            Input(.05,E(CharacterButton.Attack,true,0),E(CharacterButton.Attack,false,.05));
            Advance(.33f);
            Assert.AreEqual(CharacterState.Pushing,machine.State);
            Assert.LessOrEqual(machine.StateRemaining,tuning.actionCancelWindow+.0001f);
            Input(.39,E(CharacterButton.Attack,true,.39));
            Assert.AreEqual(CharacterState.AttackPending,machine.State);
        }
        [Test] public void HeldMovementCancelsPushOnlyInItsTail()
        {
            Input(.05,E(CharacterButton.Attack,true,0),E(CharacterButton.Attack,false,.05),E(CharacterButton.Right,true,.05));
            Advance(.30f);
            Assert.AreEqual(CharacterState.Pushing,machine.State);
            Advance(.04f);
            Assert.AreEqual(CharacterState.Moving,machine.State);
            Assert.Greater(machine.Position.x,0f);
        }
        [Test] public void WhiffKeepsEntireDashRecoveryWhileContactUsesShortRecovery()
        {
            Dash(1); Input(1.01,E(CharacterButton.Right,true,1.01));
            Advance(.65f);
            Assert.AreEqual(CharacterState.Recovering,machine.State);
            float stopped = machine.Position.x; Advance(.01f);
            Assert.AreEqual(stopped,machine.Position.x);
            machine.Reset(Vector2.zero); Dash(1); machine.ConfirmAttackContact();
            Assert.AreEqual(tuning.dashHitRecovery,machine.StateRemaining,.0001f);
        }
        [Test] public void ReactionCannotCancelAndResetClearsBufferedTap()
        {
            machine.ApplyReaction(CharacterState.Hit,Vector2.zero,.25f); Advance(.20f);
            Input(.21,E(CharacterButton.Attack,true,.21),E(CharacterButton.Right,true,.21));
            Input(.22,E(CharacterButton.Attack,false,.22));
            Assert.AreEqual(CharacterState.Hit,machine.State);
            machine.Reset(Vector2.zero); Advance(.1f);
            Assert.AreEqual(CharacterState.Idle,machine.State);
        }
        [Test] public void BufferedHeldAttackStartsChargeClockWhenRecoveryEnds()
        {
            machine.ApplyReaction(CharacterState.Hit,Vector2.zero,.25f); Advance(.20f);
            Input(.21,E(CharacterButton.Attack,true,.21)); Advance(.06f);
            Assert.AreEqual(CharacterState.AttackPending,machine.State);
            Assert.Less(machine.Charge01,.02f);
        }
        [Test] public void BackstepButtonUsesCooldownAndBriefEvasion()
        {
            Input(0,E(CharacterButton.Backstep,true,0));
            Assert.AreEqual(CharacterState.Backstepping,machine.State); Assert.IsTrue(machine.IsEvading);
            Advance(.11f); Assert.IsFalse(machine.IsEvading);
            Input(.12,E(CharacterButton.Backstep,false,.12)); Advance(.3f);
            Input(.43,E(CharacterButton.Backstep,true,.43));
            Assert.AreEqual(CharacterState.Idle,machine.State); Assert.Greater(machine.BackstepCooldown,0);
        }
        [Test] public void KnockdownAutomaticallyRecoversWithoutDefeat()
        {
            machine.ApplyReaction(CharacterState.KnockedDown,Vector2.zero,1.2f); Advance(1);
            Assert.AreEqual(CharacterState.KnockedDown,machine.State); Advance(.21f);
            Assert.AreEqual(CharacterState.Idle,machine.State); Assert.IsTrue(machine.ControlsEnabled);
        }
        [Test] public void GrappleRequiresReleaseThenNewPressAndDoesNotMoveNormally()
        {
            Charge(); machine.EnterGrapple(); int count=0; machine.GrappleAttackPressed += _=>count++;
            Input(.5,E(CharacterButton.Attack,true,.5)); Advance(.2f); Assert.AreEqual(0,count);
            Input(.8,E(CharacterButton.Attack,false,.7),E(CharacterButton.Attack,true,.8));
            Input(1,E(CharacterButton.Attack,false,1),E(CharacterButton.Right,true,1)); Advance(.2f);
            Assert.AreEqual(1,count); Assert.AreEqual(CharacterState.Grappling,machine.State); Assert.AreEqual(Vector2.zero,machine.Position);
            machine.QueueGrappleMotion(Vector2.right*.3f); Advance(.02f); Advance(.02f); Assert.AreEqual(.3f,machine.Position.x,.0001f);
        }
        [Test] public void GrappleRetreatWaitsForApprovalAndConsumesCooldownOnlyOnSuccess()
        {
            machine.EnterGrapple(); int requested=0; machine.GrappleBackstepRequested += ()=>requested++;
            Retreat(0); Assert.AreEqual(1,requested); Assert.AreEqual(CharacterState.Grappling,machine.State); Assert.AreEqual(0,machine.BackstepCooldown);
            machine.ResolveGrappleBackstep(true); Assert.AreEqual(CharacterState.Backstepping,machine.State); Assert.Greater(machine.BackstepCooldown,0);
        }
        [Test] public void PendingGrappleRequestCannotEscapeAfterReaction()
        {
            machine.EnterGrapple(); Retreat(0); machine.ApplyReaction(CharacterState.Hit,Vector2.zero,.2f);
            machine.ResolveGrappleBackstep(true); Assert.AreEqual(CharacterState.Hit,machine.State);
        }
        [Test] public void ResetClearsCooldownLocksAndResidualMotion()
        {
            Retreat(0); machine.SetControlsEnabled(false); machine.Reset(new Vector2(4,0)); Advance(1);
            Assert.AreEqual(new Vector2(4,0),machine.Position); Assert.AreEqual(0,machine.BackstepCooldown);
            Assert.IsTrue(machine.ControlsEnabled); Assert.IsFalse(machine.LeftHeld); Assert.AreEqual(1,machine.Facing);
        }

        [TestCase(1,1)] [TestCase(2,-1)]
        public void AssignedFacingSurvivesPositionChangesAndReset(int playerId, int facing)
        {
            machine = new CharacterMachine(playerId,tuning,new Vector2(-3*facing,0));
            Assert.AreEqual(facing,machine.Facing);
            machine.CommitPosition(new Vector2(10*facing,0));
            Advance(.02f);
            Assert.AreEqual(facing,machine.Facing);
            machine.Reset(new Vector2(4*facing,0));
            Assert.AreEqual(facing,machine.Facing);
        }

        [Test] public void ResetWhileIdleRestartsStateClock()
        {
            Advance(.4f);
            Assert.Greater(machine.StateElapsed,0);
            machine.Reset(Vector2.zero);
            Assert.AreEqual(0,machine.StateElapsed);
        }

        [TestCase(1,CharacterButton.Right,1)] [TestCase(2,CharacterButton.Left,-1)]
        public void ChargedDashUsesAssignedForwardDirection(int playerId, CharacterButton forward, int facing)
        {
            machine = new CharacterMachine(playerId,tuning,new Vector2(10*facing,0));
            float start = machine.Position.x;
            Input(0,E(CharacterButton.Attack,true,0));
            Input(1,E(CharacterButton.Attack,false,1));
            Assert.AreEqual(CharacterState.Dashing,machine.State);
            Advance(.1f);
            Assert.Greater((machine.Position.x-start)*facing,0);
        }

        [TestCase(1,CharacterButton.Left,1)] [TestCase(2,CharacterButton.Right,-1)]
        public void DoubleTapUsesAssignedBackwardDirection(int playerId, CharacterButton backward, int facing)
        {
            machine = new CharacterMachine(playerId,tuning,new Vector2(10*facing,0));
            float start = machine.Position.x;
            Input(.1,E(backward,true,0),E(backward,false,.05),E(backward,true,.1));
            Assert.AreEqual(CharacterState.Backstepping,machine.State);
            Advance(.1f);
            Assert.Less((machine.Position.x-start)*facing,0);
        }
    }
}
