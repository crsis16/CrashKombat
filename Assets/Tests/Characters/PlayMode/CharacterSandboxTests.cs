#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using CrashKombat.CharacterSandbox;

namespace CrashKombat.Characters.Tests
{
    public class CharacterSandboxTests
    {
        private CharacterWorld world;
        private Keyboard keyboard;
        [UnitySetUp] public IEnumerator Setup()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/CharacterSandbox_A.unity",new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            world = Object.FindObjectOfType<CharacterWorld>();
            Assert.IsNotNull(world); world.SetPaused(true);
        }
        [UnityTearDown] public IEnumerator Teardown()
        {
            if(world) world.SetPaused(true);
            if(keyboard!=null) { InputSystem.RemoveDevice(keyboard); keyboard=null; }
            yield return null;
        }

        [UnityTest] public IEnumerator SceneHasIndependentActorsAndNewInputUi()
        {
            Assert.AreEqual(2,world.Actors.Length);
            Assert.AreNotSame(world.Actors[0].Tuning,world.Actors[1].Tuning);
            Assert.IsNotNull(Object.FindObjectOfType<InputSystemUIInputModule>());
            Assert.IsNull(Object.FindObjectOfType<UnityEngine.EventSystems.StandaloneInputModule>());
            Assert.IsTrue(world.Actors[0].InputSource != world.Actors[1].InputSource);
            Assert.AreEqual(InputSettings.UpdateMode.ProcessEventsInDynamicUpdate,InputSystem.settings.updateMode);
            yield return null;
        }
        [UnityTest] public IEnumerator ExternalMotionIsExecutedOnceAndActorsRemainIndependent()
        {
            var a=world.Actors[0]; var b=world.Actors[1]; Vector2 start=a.Motor.Position, other=b.Motor.Position;
            a.EnterGrapple(); a.QueueGrappleMotion(Vector2.right*.4f);
            world.SingleStep(); world.SingleStep();
            Assert.AreEqual(start.x+.4f,a.Motor.Position.x,.001f); Assert.AreEqual(other,b.Motor.Position);
            a.ApplyReaction(CharacterState.Hit,Vector2.left*.6f,.2f);
            for(int i=0;i<10;i++) world.SingleStep();
            Assert.AreEqual(start.x-.2f,a.Motor.Position.x,.001f);
            Assert.AreEqual(CharacterState.Idle,a.Machine.State);
            yield return null;
        }
        [UnityTest] public IEnumerator PauseFreezesTimersAndSingleStepAdvancesOneTick()
        {
            var a=world.Actors[0]; a.ApplyReaction(CharacterState.KnockedDown,Vector2.zero,1.2f);
            float remaining=a.Machine.StateRemaining;
            yield return new WaitForSecondsRealtime(.1f);
            Assert.AreEqual(remaining,a.Machine.StateRemaining);
            world.SingleStep(); Assert.AreEqual(remaining-.02f,a.Machine.StateRemaining,.0001f);
            world.ResetAll(); Assert.AreEqual(CharacterState.Idle,a.Machine.State); Assert.AreEqual(0,a.Machine.BackstepCooldown);
        }
        [UnityTest] public IEnumerator PoseDoesNotResizeBodyAndReactionRecovers()
        {
            var a=world.Actors[0]; var collider=a.GetComponent<BoxCollider2D>(); Vector2 size=collider.size;
            a.ApplyReaction(CharacterState.KnockedDown,Vector2.zero,.1f); yield return null;
            Assert.AreEqual(size,collider.size); Assert.AreEqual(90,a.transform.Find("Pose").localEulerAngles.z,.01f);
            for(int i=0;i<6;i++) world.SingleStep(); yield return null;
            Assert.AreEqual(CharacterState.Idle,a.Machine.State); Assert.AreEqual(size,collider.size);
            Assert.AreEqual(0,a.transform.Find("Pose").localEulerAngles.z,.01f);
        }
        [UnityTest] public IEnumerator ConstraintIsAppliedByMotorAndRuntimeTuningDoesNotEditAsset()
        {
            var a=world.Actors[0]; float x=a.Motor.Position.x;
            a.Motor.Constraint=new ClampX(x+.1f); a.EnterGrapple(); a.QueueGrappleMotion(Vector2.right*2);
            world.SingleStep(); Assert.AreEqual(x+.1f,a.Motor.Position.x,.001f); Assert.AreEqual(a.Motor.Position,a.Machine.Position);
            var asset=AssetDatabase.LoadAssetAtPath<CharacterTuning>("Assets/Data/Characters/DefaultCharacterTuning.asset");
            float original=asset.moveSpeed; a.Tuning.moveSpeed=9;
            Assert.AreEqual(original,asset.moveSpeed); Assert.AreNotEqual(9,world.Actors[1].Tuning.moveSpeed);
            yield return null;
        }
        [UnityTest] public IEnumerator ActualSceneActionsDriveBothActorsAndSurvivePause()
        {
            keyboard=InputSystem.AddDevice<Keyboard>();
            world.SetPaused(false); world.enabled=false; // Advance explicitly while keeping input enabled.
            InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.W,Key.UpArrow)); InputSystem.Update();
            world.SimulateOnce();
            Assert.AreEqual(CharacterState.AttackPending,world.Actors[0].Machine.State);
            Assert.AreEqual(CharacterState.AttackPending,world.Actors[1].Machine.State);
            InputSystem.QueueStateEvent(keyboard,new KeyboardState()); InputSystem.Update(); world.SimulateOnce();
            Assert.AreEqual(CharacterState.Pushing,world.Actors[0].Machine.State);
            Assert.AreEqual(CharacterState.Pushing,world.Actors[1].Machine.State);
            world.ResetAll();
            InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.D)); InputSystem.Update(); world.SimulateOnce();
            Assert.Greater(world.Actors[0].Motor.Position.x,-3);
            world.SetPaused(true); float x=world.Actors[0].Motor.Position.x;
            world.SetPaused(false); InputSystem.Update(); world.SimulateOnce();
            Assert.AreEqual(x,world.Actors[0].Motor.Position.x);
            InputSystem.QueueStateEvent(keyboard,new KeyboardState()); InputSystem.Update(); world.SimulateOnce();
            InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.D)); InputSystem.Update(); world.SimulateOnce();
            Assert.Greater(world.Actors[0].Motor.Position.x,x);
            world.enabled=true;
            yield return null;
        }

        [UnityTest] public IEnumerator SingleForwardMoverKeepsAdvancingAndPushesOpponent()
        {
            keyboard=InputSystem.AddDevice<Keyboard>();
            var mover=world.Actors[0]; var opponent=world.Actors[1];
            mover.ResetCharacter(new Vector2(-.45f,1.4f));
            opponent.ResetCharacter(new Vector2(.45f,1.4f));
            world.SetPaused(false); world.enabled=false;

            InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.D)); InputSystem.Update();
            world.SimulateOnce();

            Assert.Greater(mover.Motor.Position.x,-.45f);
            Assert.Greater(opponent.Motor.Position.x,.45f);
            Assert.AreEqual(CharacterState.Unbalanced,opponent.Machine.State);
            world.SetPaused(true); world.enabled=true;
            yield return null;
        }

        [UnityTest] public IEnumerator OpposingForwardMoversEnterGrappleInsteadOfKnockingBack()
        {
            keyboard=InputSystem.AddDevice<Keyboard>();
            var left=world.Actors[0]; var right=world.Actors[1];
            left.ResetCharacter(new Vector2(-.525f,1.4f));
            right.ResetCharacter(new Vector2(.525f,1.4f));
            world.SetPaused(false); world.enabled=false;

            InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.D,Key.LeftArrow)); InputSystem.Update();
            world.SimulateOnce();

            Assert.AreEqual(CharacterState.Grappling,left.Machine.State);
            Assert.AreEqual(CharacterState.Grappling,right.Machine.State);
            Assert.Greater(left.Motor.Position.x,-.525f);
            Assert.Less(right.Motor.Position.x,.525f);
            Assert.AreEqual(1f,right.Motor.Position.x-left.Motor.Position.x,.001f);
            world.SetPaused(true); world.enabled=true;
            yield return null;
        }

        [UnityTest] public IEnumerator GrappleCanRestartAfterAWinAndPlayersCanAttackAfterward()
        {
            var left=world.Actors[0]; var right=world.Actors[1];
            left.ResetCharacter(new Vector2(-.525f,1.4f));
            right.ResetCharacter(new Vector2(.525f,1.4f));
            world.SetPaused(false); world.enabled=false;

            left.Machine.Step(0,new[]{new CharacterInputEvent(CharacterButton.Right,true,.02)},.02);
            right.Machine.Step(0,new[]{new CharacterInputEvent(CharacterButton.Left,true,.02)},.02);
            world.SimulateOnce();
            Assert.AreEqual(CharacterState.Grappling,left.Machine.State);
            Assert.AreEqual(CharacterState.Grappling,right.Machine.State);

            left.Machine.Step(0,new[]{new CharacterInputEvent(CharacterButton.Attack,true,.04)},.04); world.SimulateOnce();
            left.Machine.Step(0,new[]{new CharacterInputEvent(CharacterButton.Attack,false,.06)},.06); world.SimulateOnce();
            left.Machine.Step(0,new[]{new CharacterInputEvent(CharacterButton.Attack,true,.08)},.08); world.SimulateOnce();
            left.Machine.Step(0,new[]{new CharacterInputEvent(CharacterButton.Attack,false,.10)},.10); world.SimulateOnce();
            right.Machine.Step(0,new[]{new CharacterInputEvent(CharacterButton.Attack,true,.12)},.12); world.SimulateOnce();
            right.Machine.Step(0,new[]{new CharacterInputEvent(CharacterButton.Attack,false,.14)},.14); world.SimulateOnce();
            world.SimulateOnce(); world.SimulateOnce();
            right.Machine.Step(0,new[]{new CharacterInputEvent(CharacterButton.Attack,true,.20)},.20); world.SimulateOnce();
            right.Machine.Step(0,new[]{new CharacterInputEvent(CharacterButton.Attack,false,.22)},.22); world.SimulateOnce();

            Assert.AreNotEqual(CharacterState.Grappling,left.Machine.State);
            Assert.AreNotEqual(CharacterState.Grappling,right.Machine.State);
            Assert.Greater(right.Motor.Position.x-left.Motor.Position.x,1f);

            left.Machine.Step(0,new[]{new CharacterInputEvent(CharacterButton.Right,true,.24)},.24);
            right.Machine.Step(0,new[]{new CharacterInputEvent(CharacterButton.Left,true,.24)},.24);
            for(int i=0;i<20;i++) world.SimulateOnce();
            Assert.AreEqual(CharacterState.Grappling,left.Machine.State,"second D contact must start another grapple");
            Assert.AreEqual(CharacterState.Grappling,right.Machine.State,"both players must enter the second grapple");

            world.ResetAll();
            world.SetPaused(true); world.enabled=true;
            yield return null;
        }

        [UnityTest] public IEnumerator BothPlayersSelectTheirOwnActionClipsAndKeepAssignedFacing()
        {
            foreach (var actor in world.Actors)
            {
                int facing = actor.Machine.Facing;
                var forward = facing > 0 ? CharacterButton.Right : CharacterButton.Left;
                var backward = facing > 0 ? CharacterButton.Left : CharacterButton.Right;
                var pose = actor.transform.Find("Pose");
                var animator = pose.GetComponent<Animator>();
                Assert.IsNotNull(animator);
                Vector2 bodySize = actor.GetComponent<BoxCollider2D>().size;
                string prefix = "P" + actor.Snapshot.PlayerId + "_";

                actor.ResetCharacter(); yield return null;
                AssertAnimation(pose,prefix+"Idle");
                actor.Machine.Step(.1f,new[]{new CharacterInputEvent(forward,true,0)},.1);
                yield return null; AssertAnimation(pose,prefix+"WalkForward");
                actor.ResetCharacter();
                actor.Machine.Step(.1f,new[]{new CharacterInputEvent(backward,true,0)},.1);
                yield return null; AssertAnimation(pose,prefix+"WalkBackward");

                actor.ResetCharacter();
                actor.Machine.Step(.1f,new[]{new CharacterInputEvent(CharacterButton.Attack,true,0),new CharacterInputEvent(CharacterButton.Attack,false,.05)},.1);
                yield return null; AssertAnimation(pose,prefix+"Push");
                actor.ResetCharacter();
                actor.Machine.Step(.3f,new[]{new CharacterInputEvent(CharacterButton.Attack,true,0)},.3);
                yield return null; AssertAnimation(pose,prefix+"Charge");
                actor.Machine.Step(.1f,new[]{new CharacterInputEvent(forward,true,.4)},.4);
                yield return null; AssertAnimation(pose,prefix+"Dash");

                actor.ResetCharacter();
                actor.Machine.Step(.05f,new[]{new CharacterInputEvent(backward,true,0),new CharacterInputEvent(backward,false,.05),new CharacterInputEvent(backward,true,.1)},.1);
                yield return null; AssertAnimation(pose,prefix+"DodgeBack");
                actor.Machine.Step(.5f,new[]{new CharacterInputEvent(backward,false,.2)},.6);
                yield return null; AssertAnimation(pose,prefix+"Idle");
                Assert.AreEqual(facing < 0,pose.GetComponent<SpriteRenderer>().flipX);
                Assert.Greater(pose.localScale.x,0,"SpriteRenderer owns mirroring; Pose must not mirror a second time.");
                Assert.AreEqual(bodySize,actor.GetComponent<BoxCollider2D>().size);

                actor.EnterGrapple(); yield return null;
                AssertAnimation(pose,prefix+"Grapple");
                Assert.IsFalse(pose.GetComponent<SpriteRenderer>().flipX,"Grapple frames already face the opposing side.");
                actor.ExitGrapple(); yield return null;
                Assert.AreEqual(facing < 0,pose.GetComponent<SpriteRenderer>().flipX);
            }
        }

        [UnityTest] public IEnumerator AnimationFreezesWhilePausedAndTracksSingleStepAndReset()
        {
            var actor = world.Actors[0]; var pose = actor.transform.Find("Pose");
            var animator = pose.GetComponent<Animator>();
            var renderer = pose.GetComponent<SpriteRenderer>();
            actor.ResetCharacter();
            for(int i=0;i<12;i++) world.SingleStep();
            yield return null;
            float progress = animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
            Sprite frame = renderer.sprite;
            yield return new WaitForSecondsRealtime(.1f);
            Assert.AreEqual(progress,animator.GetCurrentAnimatorStateInfo(0).normalizedTime,.0001f);
            Assert.AreEqual(frame,renderer.sprite);
            world.SingleStep(); yield return null;
            Assert.Greater(animator.GetCurrentAnimatorStateInfo(0).normalizedTime,progress);
            actor.ResetCharacter(); yield return null;
            Assert.AreEqual(0,animator.GetCurrentAnimatorStateInfo(0).normalizedTime,.0001f);
            AssertAnimation(pose,"P1_Idle");
        }

        private static void AssertAnimation(Transform pose, string name)
        {
            var animator = pose.GetComponent<Animator>();
            Assert.IsTrue(animator.GetCurrentAnimatorStateInfo(0).IsName(name),"Expected animation "+name);
            var clip = System.Array.Find(animator.runtimeAnimatorController.animationClips,c=>c.name==name);
            var binding = new EditorCurveBinding {path="",type=typeof(SpriteRenderer),propertyName="m_Sprite"};
            var keys = AnimationUtility.GetObjectReferenceCurve(clip,binding);
            Assert.IsNotEmpty(keys,"Clip has no sprite frames: "+name);
            float time = Mathf.Repeat(animator.GetCurrentAnimatorStateInfo(0).normalizedTime,1)*clip.length;
            Object expected = keys[0].value;
            foreach(var key in keys) if(key.time<=time+.00001f) expected=key.value;
            Assert.AreEqual(expected,pose.GetComponent<SpriteRenderer>().sprite,"Sprite frame did not match "+name);
        }
        private sealed class ClampX : ICharacterMotionConstraint
        {
            private readonly float maximum; public ClampX(float value) { maximum=value; }
            public Vector2 Constrain(CharacterActor actor,Vector2 from,Vector2 proposed) => new Vector2(Mathf.Min(maximum,proposed.x),proposed.y);
        }
    }
}
#endif
