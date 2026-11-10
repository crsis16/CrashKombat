using System;
using System.Collections.Generic;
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
        private BCombatantSnapshot? resolvingLeft, resolvingRight;
        private readonly Dictionary<int, bool> attackContacts = new Dictionary<int, bool>();
        private readonly Dictionary<CharacterActor, Action<int>> attackStarts = new Dictionary<CharacterActor, Action<int>>();
        private readonly Dictionary<CharacterActor, Action<int>> attackEnds = new Dictionary<CharacterActor, Action<int>>();

        public event Action<BCombatEvent> CombatEvent;
        public event Action<BCombatEvent, float> HitstopRequested;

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
                CharacterActor owner = actor;
                attackStarts[actor] = _ => attackContacts[owner.Machine.PlayerId] = false;
                attackEnds[actor] = _ => OnAttackEnded(owner);
                actor.AttackStarted += attackStarts[actor];
                actor.AttackEnded += attackEnds[actor];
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

            bool bodyContact = resolver.TryResolveBodyBlock(leftState, rightState, out float separation);
            bodyContactLatched = bodyContact;
            Vector2 leftPosition = leftState.position;
            Vector2 rightPosition = rightState.position;
            if (bodyContact)
                SeparateBodies(leftState, rightState, separation, ref leftPosition, ref rightPosition);

            leftState.position = leftPosition;
            rightState.position = rightPosition;
            bool leftAttacks = leftState.attackActive;
            bool rightAttacks = rightState.attackActive;
            // One attack can emit several events after contact has already ended Dashing.
            // Keep its original kind for the entire synchronous resolution.
            resolvingLeft = leftState;
            resolvingRight = rightState;
            try
            {
                if (leftAttacks)
                    resolver.ResolveAttackPair(leftState, rightState);
                else if (rightAttacks)
                    resolver.ResolveAttackPair(rightState, leftState);
            }
            finally
            {
                resolvingLeft = resolvingRight = null;
            }

            clock = stepTime;
            Vector2[] result = new Vector2[2];
            if (first == left) { result[0] = leftPosition; result[1] = rightPosition; }
            else { result[0] = rightPosition; result[1] = leftPosition; }
            return result;
        }

        public BCombatantState GetState(int id) => resolver.GetOrCreateState(id);
        public GrappleProgress GetGrappleProgress(int id) => resolver.GetGrappleProgress(id);

        public void ResetPlayer(int id)
        {
            attackContacts.Remove(id);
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
            bodyContactLatched = false;
            attackContacts.Clear();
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
                rightPosition.x += (left.facingSign == 0 ? 1 : left.facingSign) * separation *
                    DistanceScale(left.id, right.id);
            else if (right.forwardMoveActive && !left.forwardMoveActive)
                leftPosition.x += (right.facingSign == 0 ? -1 : right.facingSign) * separation *
                    DistanceScale(right.id, left.id);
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
                isEvading = state.IsEvading,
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
            value = value.WithKnockbackDistance(value.knockbackDistance * DistanceScale(source, target));
            bool chargedHit = source && source.Machine.State == CharacterState.Dashing;
            BCombatantSnapshot? attack = resolvingLeft?.id == value.sourceId ? resolvingLeft :
                resolvingRight?.id == value.sourceId ? resolvingRight : null;
            if (attack.HasValue)
                chargedHit = attack.Value.attackActive && attack.Value.attackKind == BAttackKind.Charge;
            bool contact = value.type == BCombatEventType.Hit || value.type == BCombatEventType.ProtectedContact ||
                value.type == BCombatEventType.Knockback ||
                value.type == BCombatEventType.ClashEven || value.type == BCombatEventType.ClashOverpowered ||
                value.type == BCombatEventType.Knockdown || value.type == BCombatEventType.GrappleStarted;
            if (contact)
            {
                attackContacts[value.sourceId] = true;
                if (value.type == BCombatEventType.ClashEven || value.type == BCombatEventType.ClashOverpowered ||
                    value.type == BCombatEventType.GrappleStarted) attackContacts[value.targetId] = true;
            }
            switch (value.type)
            {
                case BCombatEventType.ClashEven:
                case BCombatEventType.ClashOverpowered:
                    source?.ConfirmAttackContact(); target?.ConfirmAttackContact();
                    break;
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
                case BCombatEventType.Knockback:
                    if (target && target.Machine.State != CharacterState.KnockedDown)
                    {
                        int direction = value.directionSign != 0 ? value.directionSign : AwayFrom(source, target);
                        React(target, CharacterState.Hit, direction,
                            Mathf.Max(0.01f, target.Tuning.debugHitDuration), value.knockbackDistance);
                    }
                    source?.ConfirmAttackContact();
                    break;
                case BCombatEventType.Hit:
                    source?.ConfirmAttackContact();
                    break;
                case BCombatEventType.Knockdown:
                    source?.ConfirmAttackContact();
                    if (target)
                    {
                        int direction = value.directionSign != 0 ? value.directionSign : AwayFrom(source, target);
                        target.ApplyReaction(CharacterState.KnockedDown,
                            Vector2.right * direction * value.knockbackDistance,
                            Mathf.Max(0.4f, target.Tuning.knockdownDuration));
                    }
                    break;
            }

            CombatEvent?.Invoke(value.WithChargedAttack(chargedHit));
            float hitstop = resolver.Config.HitstopDurationFor(value.type);
            if (value.type == BCombatEventType.Hit && chargedHit)
                hitstop = Mathf.Max(hitstop, resolver.Config.hitstopChargeDuration);
            if (hitstop > 0f)
                HitstopRequested?.Invoke(value, hitstop);
        }

        private void OnAttackEnded(CharacterActor actor)
        {
            int id = actor.Machine.PlayerId;
            // Interrupted actions are not whiffs. Natural completion enters Idle/Moving/Recovering.
            bool completed = actor.Machine.State == CharacterState.Idle || actor.Machine.State == CharacterState.Moving ||
                actor.Machine.State == CharacterState.Recovering;
            if (completed && attackContacts.TryGetValue(id, out bool contact) && !contact)
                resolver.ResolveWhiff(new BCombatantSnapshot { id = id }, default);
            attackContacts.Remove(id);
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

        private float DistanceScale(int sourceId, int targetId) =>
            DistanceScale(Find(sourceId), Find(targetId));

        private static float DistanceScale(CharacterActor source, CharacterActor target)
        {
            bool selfReaction = source && target && source.Machine.PlayerId == target.Machine.PlayerId;
            float outgoing = source && !selfReaction ? Mathf.Max(0f, source.OutgoingPushDistanceMultiplier) : 1f;
            float incoming = target ? Mathf.Max(0f, target.IncomingPushDistanceMultiplier) : 1f;
            return outgoing * incoming;
        }

        private void Unbind()
        {
            if (actors == null) return;
            foreach (CharacterActor actor in actors)
            {
                if (!actor) continue;
                actor.GrappleAttackPressed -= OnGrapplePress;
                actor.GrappleBackstepRequested -= OnGrappleRetreat;
                if (attackStarts.TryGetValue(actor, out var started)) actor.AttackStarted -= started;
                if (attackEnds.TryGetValue(actor, out var ended)) actor.AttackEnded -= ended;
            }
            attackStarts.Clear(); attackEnds.Clear(); attackContacts.Clear();
        }

        public void Dispose()
        {
            Unbind();
            resolver.EventRaised -= HandleEvent;
        }
    }
}
