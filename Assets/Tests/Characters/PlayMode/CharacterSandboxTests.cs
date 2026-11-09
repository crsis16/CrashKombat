#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace CrashKombat.Characters.Tests
{
    public class CharacterSandboxTests
    {
        private CharacterWorld world;
        private Keyboard keyboard;
        private InputSettings originalSettings, testSettings;
        [UnitySetUp] public IEnumerator Setup()
        {
            originalSettings=InputSystem.settings;
            testSettings=Object.Instantiate(originalSettings);
            testSettings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            testSettings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings=testSettings;
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/CharacterSandbox_A.unity",new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            world = Object.FindObjectOfType<CharacterWorld>();
            Assert.IsNotNull(world); world.enabled = false;
            foreach(var actor in world.Actors) actor.SendMessage("OnApplicationFocus",true);
        }
        [UnityTearDown] public IEnumerator Teardown()
        {
            if(world) world.enabled = false;
            if(keyboard!=null) { InputSystem.RemoveDevice(keyboard); keyboard=null; }
            InputSystem.settings=originalSettings; if(testSettings) Object.Destroy(testSettings);
            yield return null;
        }

        [UnityTest] public IEnumerator SceneHasIndependentActorsAndInput()
        {
            Assert.AreEqual(2,world.Actors.Length);
            Assert.AreNotSame(world.Actors[0].Tuning,world.Actors[1].Tuning);
            Assert.IsTrue(world.Actors[0].InputSource != world.Actors[1].InputSource);
            Assert.AreEqual(InputSettings.UpdateMode.ProcessEventsInDynamicUpdate,InputSystem.settings.updateMode);
            yield return null;
        }
        [UnityTest] public IEnumerator ExternalMotionIsExecutedOnceAndActorsRemainIndependent()
        {
            var a=world.Actors[0]; var b=world.Actors[1]; Vector2 start=a.Motor.Position, other=b.Motor.Position;
            a.EnterGrapple(); a.QueueGrappleMotion(Vector2.right*.4f);
            world.SimulateOnce(); world.SimulateOnce();
            Assert.AreEqual(start.x+.4f,a.Motor.Position.x,.001f); Assert.AreEqual(other,b.Motor.Position);
            a.ApplyReaction(CharacterState.Hit,Vector2.left*.6f,.2f);
            for(int i=0;i<10;i++) world.SimulateOnce();
            Assert.AreEqual(start.x-.2f,a.Motor.Position.x,.001f);
            Assert.AreEqual(CharacterState.Idle,a.Machine.State);
            yield return null;
        }
        [UnityTest] public IEnumerator PoseDoesNotResizeBodyAndReactionRecovers()
        {
            var a=world.Actors[0]; var collider=a.GetComponent<BoxCollider2D>(); Vector2 size=collider.size;
            a.ApplyReaction(CharacterState.KnockedDown,Vector2.zero,.1f); yield return null;
            Assert.AreEqual(size,collider.size); Assert.AreEqual(0,a.transform.Find("Pose").localEulerAngles.z,.01f,
                "BigLaunch starts upright; the artwork supplies the fall instead of an immediate 90 degree turn");
            for(int i=0;i<6;i++) world.SimulateOnce(); yield return null;
            Assert.AreEqual(CharacterState.Idle,a.Machine.State); Assert.AreEqual(size,collider.size);
            Assert.AreEqual(0,a.transform.Find("Pose").localEulerAngles.z,.01f);
        }
        [UnityTest] public IEnumerator ConstraintIsAppliedByMotorAndRuntimeTuningDoesNotEditAsset()
        {
            var a=world.Actors[0]; float x=a.Motor.Position.x;
            a.Motor.Constraint=new ClampX(x+.1f); a.EnterGrapple(); a.QueueGrappleMotion(Vector2.right*2);
            world.SimulateOnce(); Assert.AreEqual(x+.1f,a.Motor.Position.x,.001f); Assert.AreEqual(a.Motor.Position,a.Machine.Position);
            var asset=AssetDatabase.LoadAssetAtPath<CharacterTuning>("Assets/Data/Characters/DefaultCharacterTuning.asset");
            float original=asset.moveSpeed; a.Tuning.moveSpeed=9;
            Assert.AreEqual(original,asset.moveSpeed); Assert.AreNotEqual(9,world.Actors[1].Tuning.moveSpeed);
            yield return null;
        }
        [UnityTest] public IEnumerator ActualSceneActionsDriveBothActors()
        {
            keyboard=InputSystem.AddDevice<Keyboard>();
            world.enabled=false;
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
            yield return null;
        }

        [UnityTest] public IEnumerator SingleForwardMoverKeepsAdvancingAndPushesOpponent()
        {
            keyboard=InputSystem.AddDevice<Keyboard>();
            var mover=world.Actors[0]; var opponent=world.Actors[1];
            mover.ResetCharacter(new Vector2(-.45f,1.4f));
            opponent.ResetCharacter(new Vector2(.45f,1.4f));
            world.enabled=false;

            InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.D)); InputSystem.Update();
            world.SimulateOnce();

            Assert.Greater(mover.Motor.Position.x,-.45f);
            Assert.Greater(opponent.Motor.Position.x,.45f);
            Assert.AreEqual(CharacterState.Unbalanced,opponent.Machine.State);
            yield return null;
        }

        [UnityTest] public IEnumerator OpposingForwardMoversEnterGrappleInsteadOfKnockingBack()
        {
            keyboard=InputSystem.AddDevice<Keyboard>();
            var left=world.Actors[0]; var right=world.Actors[1];
            left.ResetCharacter(new Vector2(-.525f,1.4f));
            right.ResetCharacter(new Vector2(.525f,1.4f));
            world.enabled=false;

            InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.D,Key.LeftArrow)); InputSystem.Update();
            world.SimulateOnce();

            Assert.AreEqual(CharacterState.Grappling,left.Machine.State);
            Assert.AreEqual(CharacterState.Grappling,right.Machine.State);
            Assert.Greater(left.Motor.Position.x,-.525f);
            Assert.Less(right.Motor.Position.x,.525f);
            Assert.AreEqual(1f,right.Motor.Position.x-left.Motor.Position.x,.001f);
            yield return null;
        }

        [UnityTest] public IEnumerator GrappleAttackPressDoesNotStartNormalAttackOrHit()
        {
            keyboard=InputSystem.AddDevice<Keyboard>();
            var left=world.Actors[0]; var right=world.Actors[1];
            left.ResetCharacter(new Vector2(-.525f,1.4f));
            right.ResetCharacter(new Vector2(.525f,1.4f));
            world.enabled=false;
            int attackStarts=0, directHits=0;
            left.AttackStarted += _=>attackStarts++;
            world.CombatEvent += value =>
            {
                if(value.type==CrashKombat.Combat.BCombatEventType.Hit ||
                   value.type==CrashKombat.Combat.BCombatEventType.Knockback ||
                   value.type==CrashKombat.Combat.BCombatEventType.ClashEven ||
                   value.type==CrashKombat.Combat.BCombatEventType.ClashOverpowered)
                    directHits++;
            };

            InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.D,Key.LeftArrow)); InputSystem.Update();
            world.SimulateOnce();
            Assert.AreEqual(CharacterState.Grappling,left.Machine.State);
            Assert.AreEqual(CharacterState.Grappling,right.Machine.State);

            InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.W)); InputSystem.Update();
            world.SimulateOnce();
            Assert.AreEqual(CharacterState.Grappling,left.Machine.State);
            Assert.AreEqual(0,attackStarts);
            Assert.AreEqual(0,directHits);
            yield return null;
        }

        [UnityTest] public IEnumerator GrappleCanRestartAfterAWinAndPlayersCanAttackAfterward()
        {
            var left=world.Actors[0]; var right=world.Actors[1];
            left.ResetCharacter(new Vector2(-.525f,1.4f));
            right.ResetCharacter(new Vector2(.525f,1.4f));
            world.enabled=false;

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
            // New tuning requires two consecutive speed wins. Give P2 two clear faster intervals.
            left.Machine.Step(0,new[]{new CharacterInputEvent(CharacterButton.Attack,true,.24)},.24); world.SimulateOnce();
            left.Machine.Step(0,new[]{new CharacterInputEvent(CharacterButton.Attack,false,.26)},.26); world.SimulateOnce();
            right.Machine.Step(0,new[]{new CharacterInputEvent(CharacterButton.Attack,true,.28)},.28); world.SimulateOnce();
            right.Machine.Step(0,new[]{new CharacterInputEvent(CharacterButton.Attack,false,.30)},.30); world.SimulateOnce();
            world.SimulateOnce();

            Assert.AreNotEqual(CharacterState.Grappling,left.Machine.State);
            Assert.AreNotEqual(CharacterState.Grappling,right.Machine.State);
            Assert.Greater(right.Motor.Position.x-left.Motor.Position.x,1f);

            left.Machine.Step(0,new[]{new CharacterInputEvent(CharacterButton.Right,true,.34)},.34);
            right.Machine.Step(0,new[]{new CharacterInputEvent(CharacterButton.Left,true,.34)},.34);
            for(int i=0;i<20;i++) world.SimulateOnce();
            Assert.AreEqual(CharacterState.Grappling,left.Machine.State,"second D contact must start another grapple");
            Assert.AreEqual(CharacterState.Grappling,right.Machine.State,"both players must enter the second grapple");

            world.ResetAll();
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
                actor.Machine.Step(.1f,new[]{new CharacterInputEvent(forward,true,.4),new CharacterInputEvent(CharacterButton.Attack,false,.4)},.4);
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

        [UnityTest] public IEnumerator AnimationTracksSimulationTicksAndReset()
        {
            var actor = world.Actors[0]; var pose = actor.transform.Find("Pose");
            var animator = pose.GetComponent<Animator>();
            var renderer = pose.GetComponent<SpriteRenderer>();
            actor.ResetCharacter();
            for(int i=0;i<12;i++) world.SimulateOnce();
            yield return null;
            float progress = animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
            Sprite frame = renderer.sprite;
            yield return new WaitForSecondsRealtime(.1f);
            Assert.AreEqual(progress,animator.GetCurrentAnimatorStateInfo(0).normalizedTime,.0001f);
            Assert.AreEqual(frame,renderer.sprite);
            world.SimulateOnce(); yield return null;
            Assert.Greater(animator.GetCurrentAnimatorStateInfo(0).normalizedTime,progress);
            actor.ResetCharacter(); yield return null;
            Assert.AreEqual(0,animator.GetCurrentAnimatorStateInfo(0).normalizedTime,.0001f);
            AssertAnimation(pose,"P1_Idle");
        }

        [UnityTest] public IEnumerator HitstopFreezesSimulationAndKeepsQueuedInputWithoutWhiff()
        {
            keyboard=InputSystem.AddDevice<Keyboard>();
            world.ResetAll(); world.EnableHitstop=true;
            var attacker=world.Actors[0]; var target=world.Actors[1];
            attacker.ResetCharacter(new Vector2(-.5f,1.4f));
            target.ResetCharacter(new Vector2(.5f,1.4f));
            int hits=0,whiffs=0;
            System.Action<CrashKombat.Combat.BCombatEvent> observer=e=>
            { if(e.type==CrashKombat.Combat.BCombatEventType.Hit) hits++; if(e.type==CrashKombat.Combat.BCombatEventType.Whiff) whiffs++; };
            world.CombatEvent+=observer;
            try
            {
                attacker.Machine.Step(0,new[]{new CharacterInputEvent(CharacterButton.Attack,true,0),new CharacterInputEvent(CharacterButton.Attack,false,.05)},.05);
                for(int i=0;i<8 && world.HitstopRemaining<=0;i++) world.AdvanceFrame(.02f);
                Assert.AreEqual(1,hits); Assert.AreEqual(0,whiffs);
                Assert.Greater(world.HitstopRemaining,0f);
                float remaining=target.Machine.StateRemaining;
                Vector2 position=target.Motor.Position;
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.W)); InputSystem.Update();
                world.AdvanceFrame(.01f);
                Assert.AreEqual(remaining,target.Machine.StateRemaining,.00001f);
                Assert.AreEqual(position,target.Motor.Position);
                world.AdvanceFrame(world.HitstopRemaining+.021f);
                Assert.Greater(attacker.Machine.AttackBufferRemaining,0f,"Input captured during hitstop must survive resume.");
                Assert.Less(target.Machine.StateRemaining,remaining);
                world.ResetAll(); Assert.AreEqual(0f,world.HitstopRemaining);
            }
            finally { world.CombatEvent-=observer; }
            yield return null;
        }

        private void StartBigLaunch(bool hitstop)
        {
            world.ResetAll(); world.EnableHitstop = hitstop;
            var attacker = world.Actors[0]; var target = world.Actors[1];
            attacker.ResetCharacter(new Vector2(-.5f, 1.4f));
            target.ResetCharacter(new Vector2(.5f, 1.4f));
            // The next contact against an already dangerous target must launch them.
            world.GetCombatState(2).Reset(100f);
            attacker.Machine.Step(0, new[] {
                new CharacterInputEvent(CharacterButton.Attack, true, 0),
                new CharacterInputEvent(CharacterButton.Attack, false, .05)
            }, .05);
            for (int i = 0; i < 8 && target.Machine.State != CharacterState.KnockedDown; i++) world.AdvanceFrame(.02f);
            Assert.AreEqual(CharacterState.KnockedDown, target.Machine.State);
            Assert.Greater(world.BigLaunchSlowMotionRemaining, 0f);
        }

        [UnityTest] public IEnumerator BigLaunchSlowMotionStartsAfterHitstopAndRestoresOriginalSpeed()
        {
            float originalTimeScale = Time.timeScale;
            StartBigLaunch(true);
            var target = world.Actors[1];
            float slowRemaining = world.BigLaunchSlowMotionRemaining;
            float reactionRemaining = target.Machine.StateRemaining;
            Vector2 atHit = target.Motor.Position;
            Assert.Greater(world.HitstopRemaining, 0f);
            world.AdvanceFrame(world.HitstopRemaining);
            Assert.AreEqual(slowRemaining, world.BigLaunchSlowMotionRemaining, .00001f, "Hitstop must not consume the slow-motion window");
            Assert.AreEqual(atHit, target.Motor.Position);
            for (int i = 0; i < 5; i++) world.AdvanceFrame(.02f);
            Assert.AreEqual(.08f, world.BigLaunchSlowMotionRemaining, .0001f);
            Assert.AreEqual(.02f, reactionRemaining - target.Machine.StateRemaining, .0001f,
                "0.10 seconds at 30% advances only one 0.02 second fixed step");
            Assert.Greater(target.Motor.Position.x, atHit.x);
            for (int i = 0; i < 4; i++) world.AdvanceFrame(.02f);
            Assert.AreEqual(0f, world.BigLaunchSlowMotionRemaining, .0001f);
            float afterSlow = target.Machine.StateRemaining;
            world.AdvanceFrame(.1f);
            Assert.AreEqual(.1f, afterSlow - target.Machine.StateRemaining, .0001f);
            Assert.AreEqual(1f, world.SimulationSpeed);
            Assert.AreEqual(originalTimeScale, Time.timeScale);
            yield return null;
        }

        [UnityTest] public IEnumerator BigLaunchSlowMotionWorksWithoutHitstopAndClearsOnReset()
        {
            StartBigLaunch(false);
            Assert.AreEqual(0f, world.HitstopRemaining);
            world.SimulationSpeed = .5f;
            float before = world.Actors[1].Machine.StateRemaining;
            for (int i = 0; i < 5; i++) world.AdvanceFrame(.02f);
            Assert.AreEqual(before, world.Actors[1].Machine.StateRemaining, .0001f,
                "0.5 base speed times 0.3 slow motion accumulates less than one fixed step");
            world.ResetPlayer(1);
            Assert.AreEqual(0f, world.BigLaunchSlowMotionRemaining);
            Assert.AreEqual(.5f, world.SimulationSpeed);
            world.SimulationSpeed = 1f;
            StartBigLaunch(false);
            world.ResetAll();
            Assert.AreEqual(0f, world.BigLaunchSlowMotionRemaining);
            yield return null;
        }

        [UnityTest] public IEnumerator BigLaunchSlowMotionCanBeDisabledAndSameFrameEventsDoNotStack()
        {
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var enabledField = typeof(CharacterWorld).GetField("enableBigLaunchSlowMotion", flags);
            StartBigLaunch(false);
            float duration = world.BigLaunchSlowMotionRemaining;
            var emit = typeof(CharacterWorld).GetMethod("OnCombatEvent", flags);
            emit.Invoke(world, new object[] { new CrashKombat.Combat.BCombatEvent(CrashKombat.Combat.BCombatEventType.Knockdown, 2, 1) });
            Assert.AreEqual(duration, world.BigLaunchSlowMotionRemaining);
            enabledField.SetValue(world, false);
            world.AdvanceFrame(.1f);
            Assert.AreEqual(0f, world.BigLaunchSlowMotionRemaining);
            world.ResetAll();
            world.Actors[0].ResetCharacter(new Vector2(-.5f, 1.4f));
            world.Actors[1].ResetCharacter(new Vector2(.5f, 1.4f));
            world.GetCombatState(2).Reset(100f);
            world.Actors[0].Machine.Step(0, new[] {
                new CharacterInputEvent(CharacterButton.Attack, true, 0),
                new CharacterInputEvent(CharacterButton.Attack, false, .05)
            }, .05);
            for (int i = 0; i < 8 && world.Actors[1].Machine.State != CharacterState.KnockedDown; i++) world.AdvanceFrame(.02f);
            Assert.AreEqual(CharacterState.KnockedDown, world.Actors[1].Machine.State);
            Assert.AreEqual(0f, world.BigLaunchSlowMotionRemaining);
            yield return null;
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
