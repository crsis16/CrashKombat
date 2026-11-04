using System;
using CrashKombat.Characters;
using UnityEngine;

namespace CrashKombat.Combat
{
    /// <summary>Resolves both players from one fixed-step snapshot before either position is committed.</summary>
    public sealed class CombatCoordinator : IDisposable
    {
        private readonly BCombatResolver resolver;
        private CharacterActor[] actors;
        private float clock;
        private float stepTime;
        private double inputTimeOffset = double.NaN;
        private bool bodyContactLatched;
        private bool suppressRepeatedBodyPush;

        public event Action<BCombatEvent> CombatEvent;

        public CombatCoordinator(BCombatConfig config)
        {
            resolver = new BCombatResolver(config);
            resolver.EventRaised += HandleEvent;
        }

        public void Bind(CharacterActor[] values)
        {
            Unbind();
            actors = values;
            if (actors == null) return;
            foreach (CharacterActor actor in actors)
            {
                if (!actor) continue;
                actor.GrappleAttackPressed += OnGrapplePress;
                actor.GrappleBackstepRequested += OnGrappleRetreat;
            }
        }

        public void BeginStep(float deltaTime) => stepTime = clock + Mathf.Max(0f, deltaTime);

        public Vector2[] ResolveStep(float deltaTime)
        {
            if (actors == null || actors.Length != 2) return Array.Empty<Vector2>();
            CharacterActor first = actors[0], second = actors[1];
            if (!first || !second || first.Machine == null || second.Machine == null)
                return new[] { first ? first.Machine.Position : Vector2.zero, second ? second.Machine.Position : Vector2.zero };

            CharacterActor left = first.Machine.PlayerId < second.Machine.PlayerId ? first : second;
            CharacterActor right = left == first ? second : first;
            BCombatantSnapshot leftState = Snapshot(left);
            BCombatantSnapshot rightState = Snapshot(right);

            resolver.Tick(deltaTime, leftState);
            resolver.Tick(deltaTime, rightState);
            resolver.EndGrappleIfSeparated(leftState, rightState);
            resolver.TickGrapple(stepTime);

            suppressRepeatedBodyPush = bodyContactLatched;
            bool bodyContact = resolver.TryResolveBodyBlock(leftState, rightState, out float separation);
            bodyContactLatched = bodyContact;
            suppressRepeatedBodyPush = false;
            Vector2 leftPosition = leftState.position;
            Vector2 rightPosition = rightState.position;
            if (bodyContact)
                SeparateBodies(leftState, rightState, separation, ref leftPosition, ref rightPosition);

            leftState.position = leftPosition;
            rightState.position = rightPosition;
            bool leftAttacks = leftState.attackActive;
            bool rightAttacks = rightState.attackActive;
            if (leftAttacks)
                resolver.ResolveAttackPair(leftState, rightState);
            else if (rightAttacks)
                resolver.ResolveAttackPair(rightState, leftState);

            clock = stepTime;
            Vector2[] result = new Vector2[2];
            if (first == left) { result[0] = leftPosition; result[1] = rightPosition; }
            else { result[0] = rightPosition; result[1] = leftPosition; }
            return result;
        }

        public BCombatantState GetState(int id) => resolver.GetOrCreateState(id);

        public void ResetPlayer(int id)
        {
            if (resolver.IsGrappling(id))
            {
                foreach (CharacterActor actor in actors)
                    if (actor && actor.Machine != null && resolver.IsGrappling(actor.Machine.PlayerId))
                        actor.ExitGrapple();
            }
            resolver.ResetCombatant(id);
        }

        public void Reset()
        {
            clock = stepTime = 0f;
            inputTimeOffset = double.NaN;
            bodyContactLatched = suppressRepeatedBodyPush = false;
            resolver.ResetAll();
        }

        private void SeparateBodies(
            BCombatantSnapshot left,
            BCombatantSnapshot right,
            float separation,
            ref Vector2 leftPosition,
            ref Vector2 rightPosition)
        {
            if (separation <= 0f) return;
            if (left.forwardMoveActive && !right.forwardMoveActive)
                rightPosition.x += (left.facingSign == 0 ? 1 : left.facingSign) * separation;
            else if (right.forwardMoveActive && !left.forwardMoveActive)
                leftPosition.x += (right.facingSign == 0 ? -1 : right.facingSign) * separation;
            else
            {
                float direction = rightPosition.x >= leftPosition.x ? 1f : -1f;
                leftPosition.x -= direction * separation * 0.5f;
                rightPosition.x += direction * separation * 0.5f;
            }
        }

        private static BCombatantSnapshot Snapshot(CharacterActor actor)
        {
            CharacterMachine machine = actor.Machine;
            CharacterSnapshot state = actor.Snapshot;
            bool attackActive = state.AttackPhase == AttackPhase.Active && state.ActionId != 0;
            float radius = actor.Motor && actor.Motor.GetComponent<BoxCollider2D>()
                ? actor.Motor.GetComponent<BoxCollider2D>().bounds.extents.x : 0.4f;
            return new BCombatantSnapshot
            {
                id = state.PlayerId,
                position = machine.Position,
                bodyRadius = radius,
                facingSign = state.Facing,
                actionState = MapState(state.State),
                isStandingStill = state.State == CharacterState.Idle,
                isRetreating = state.State == CharacterState.Backstepping,
                forwardMoveActive = state.State == CharacterState.Moving && machine.MoveDirection == state.Facing,
                attackActive = attackActive,
                attackId = state.ActionId,
                attackKind = state.State == CharacterState.Dashing ? BAttackKind.Charge : BAttackKind.Short,
                attackStrength = state.State == CharacterState.Dashing ? state.AttackStrength : 0f,
                attackReach = actor.Tuning ? actor.Tuning.pushReach : 0.9f
            };
        }

        private static BActionState MapState(CharacterState state)
        {
            switch (state)
            {
                case CharacterState.AttackPending:
                case CharacterState.Charging: return BActionState.Charging;
                case CharacterState.Pushing:
                case CharacterState.Dashing: return BActionState.Attacking;
                case CharacterState.Backstepping: return BActionState.Retreating;
                case CharacterState.Recovering:
                case CharacterState.Hit:
                case CharacterState.Unbalanced: return BActionState.Recovery;
                case CharacterState.Grappling: return BActionState.Grappling;
                case CharacterState.KnockedDown: return BActionState.Defeated;
                default: return BActionState.Standing;
            }
        }

        private void OnGrapplePress(CharacterActor actor, double inputTime) =>
            resolver.SubmitGrapplePress(actor.Machine.PlayerId, MapInputTime(inputTime));

        private void OnGrappleRetreat(CharacterActor actor) =>
            resolver.SubmitGrappleRetreat(actor.Machine.PlayerId, stepTime);

        private float MapInputTime(double inputTime)
        {
            if (double.IsNaN(inputTime) || double.IsInfinity(inputTime)) return stepTime;
            if (double.IsNaN(inputTimeOffset)) inputTimeOffset = stepTime - inputTime;
            double mapped = inputTime + inputTimeOffset;
            if (mapped > stepTime)
            {
                inputTimeOffset -= mapped - stepTime;
                mapped = stepTime;
            }
            else if (mapped < clock)
            {
                inputTimeOffset += clock - mapped;
                mapped = clock;
            }
            return (float)mapped;
        }

        private void HandleEvent(BCombatEvent value)
        {
            CharacterActor source = Find(value.sourceId);
            CharacterActor target = Find(value.targetId);
            switch (value.type)
            {
                case BCombatEventType.GrappleStarted:
                    source?.EndAttack(); target?.EndAttack();
                    source?.EnterGrapple(); target?.EnterGrapple();
                    break;
                case BCombatEventType.GrappleEnded:
                    source?.ExitGrapple(); target?.ExitGrapple();
                    break;
                case BCombatEventType.GrapplePush:
                    source?.EndAttack();
                    if (target) target.QueueGrappleMotion(Vector2.right * value.directionSign * value.knockbackDistance);
                    break;
                case BCombatEventType.GrappleEscape:
                    if (value.balanceDelta < 0f) source?.ResolveGrappleBackstep(true);
                    else { source?.ResolveGrappleBackstep(true); target?.ResolveGrappleBackstep(true); }
                    break;
                case BCombatEventType.GrappleStagger:
                    React(target, CharacterState.Unbalanced, value.directionSign, 0.25f);
                    break;
                case BCombatEventType.BodyPush:
                    if (suppressRepeatedBodyPush) break;
                    if (target && target.Machine.State != CharacterState.KnockedDown)
                    {
                        target.ApplyReaction(CharacterState.Unbalanced, Vector2.zero,
                            Mathf.Max(0.01f, target.Tuning.debugHitDuration));
                    }
                    break;
                case BCombatEventType.Knockback:
                    if (target && target.Machine.State != CharacterState.KnockedDown)
                    {
                        int direction = value.directionSign != 0 ? value.directionSign : AwayFrom(source, target);
                        React(target, CharacterState.Hit, direction,
                            Mathf.Max(0.01f, target.Tuning.debugHitDuration), value.knockbackDistance);
                    }
                    source?.EndAttack();
                    break;
                case BCombatEventType.Hit:
                    source?.EndAttack();
                    break;
                case BCombatEventType.Knockdown:
                    source?.EndAttack();
                    if (target)
                    {
                        int direction = value.directionSign != 0 ? value.directionSign : AwayFrom(source, target);
                        target.ApplyReaction(CharacterState.KnockedDown,
                            Vector2.right * direction * value.knockbackDistance,
                            Mathf.Max(0.4f, target.Tuning.knockdownDuration));
                    }
                    break;
            }

            string line = $"B {value}";
            source?.LogCombatEvent(line);
            if (target && target != source) target.LogCombatEvent(line);
            CombatEvent?.Invoke(value);
        }

        private static int AwayFrom(CharacterActor source, CharacterActor target)
        {
            if (source && target && source.Machine.PlayerId != target.Machine.PlayerId)
                return target.Machine.PlayerId > source.Machine.PlayerId ? 1 : -1;
            return target && target.Machine.Facing > 0 ? -1 : 1;
        }

        private static void React(CharacterActor target, CharacterState state, int direction, float duration, float distance = 0.35f)
        {
            if (!target || target.Machine.State == CharacterState.KnockedDown) return;
            if (distance <= 0f) distance = 0.35f;
            target.ApplyReaction(state, Vector2.right * direction * distance, duration);
        }

        private CharacterActor Find(int id)
        {
            if (actors == null) return null;
            foreach (CharacterActor actor in actors)
                if (actor && actor.Machine != null && actor.Machine.PlayerId == id) return actor;
            return null;
        }

        private void Unbind()
        {
            if (actors == null) return;
            foreach (CharacterActor actor in actors)
            {
                if (!actor) continue;
                actor.GrappleAttackPressed -= OnGrapplePress;
                actor.GrappleBackstepRequested -= OnGrappleRetreat;
            }
        }

        public void Dispose()
        {
            Unbind();
            resolver.EventRaised -= HandleEvent;
        }
    }
}
