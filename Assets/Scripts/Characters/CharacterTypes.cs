using System;
using UnityEngine;

namespace CrashKombat.Characters
{
    public enum CharacterState
    {
        Idle, Moving, AttackPending, Pushing, Charging, Dashing,
        Backstepping, Recovering, Hit, Unbalanced, KnockedDown, Grappling
    }

    public enum CharacterButton { Left, Right, Attack, Backstep }
    public enum AttackPhase { None, Startup, Active, Recovery }

    public readonly struct CharacterInputEvent
    {
        public readonly CharacterButton Button;
        public readonly bool Pressed;
        public readonly double Time;
        public CharacterInputEvent(CharacterButton button, bool pressed, double time)
        { Button = button; Pressed = pressed; Time = time; }
    }

    public readonly struct CharacterSnapshot
    {
        public readonly int PlayerId, Facing, ActionId;
        public readonly CharacterState State;
        public readonly AttackPhase AttackPhase;
        public readonly Vector2 Position, Velocity;
        public readonly float Charge01, AttackStrength, BackstepCooldown, StateRemaining;
        public readonly float PushAnimationProgress;
        public readonly float AttackBufferRemaining, DirectionBufferRemaining, LastInputLatency;
        public readonly bool IsEvading;
        public readonly bool LeftHeld, RightHeld, AttackHeld, ControlsEnabled;
        public CharacterSnapshot(CharacterMachine machine)
        {
            PlayerId = machine.PlayerId; Facing = machine.Facing; ActionId = machine.ActionId;
            State = machine.State; AttackPhase = machine.Phase;
            PushAnimationProgress = machine.PushAnimationProgress;
            Position = machine.Position; Velocity = machine.Velocity;
            Charge01 = machine.Charge01; AttackStrength = machine.AttackStrength;
            BackstepCooldown = machine.BackstepCooldown; StateRemaining = machine.StateRemaining;
            AttackBufferRemaining = machine.AttackBufferRemaining; DirectionBufferRemaining = machine.DirectionBufferRemaining;
            LastInputLatency = machine.LastInputLatency; IsEvading = machine.IsEvading;
            LeftHeld = machine.LeftHeld; RightHeld = machine.RightHeld;
            AttackHeld = machine.AttackHeld; ControlsEnabled = machine.ControlsEnabled;
        }
    }

    // B can constrain proposed motion without writing a Transform or Rigidbody directly.
    public interface ICharacterMotionConstraint
    {
        Vector2 Constrain(CharacterActor actor, Vector2 from, Vector2 proposed);
    }
}
