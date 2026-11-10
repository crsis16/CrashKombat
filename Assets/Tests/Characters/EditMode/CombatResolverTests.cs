using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using CrashKombat.Combat;

public sealed class BCombatResolverTests
{
    private BCombatConfig config;
    private BCombatResolver resolver;

    [SetUp]
    public void SetUp()
    {
        config = ScriptableObject.CreateInstance<BCombatConfig>();
        // Legacy timing values must no longer trigger ordinary grapple pushes.
        config.grappleSpeedWinsRequired = 1;
        config.grappleResponseWindow = .25f;
        resolver = new BCombatResolver(config);
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(config);
    }

    [Test]
    public void ShortHitAddsShortBalanceDamage()
    {
        BCombatantSnapshot attacker = Snapshot(1, 2f, true, 1, 0f, 1f);
        BCombatantSnapshot defender = Snapshot(2, 2.5f, false, 0, 0f, 0f);

        resolver.ResolveAttackPair(attacker, defender);

        Assert.That(resolver.GetOrCreateState(2).Balance, Is.EqualTo(15f).Within(0.001f));
    }

    [Test]
    public void EvadingDefenderAvoidsAttackAndAddsBalanceToAttackerOnce()
    {
        var attacker = Snapshot(1, 0f, true, 99, 0f, 1f);
        var defender = Snapshot(2, .5f, false, 0, 0f, 0f);
        defender.isEvading = true;
        resolver.ResolveAttackPair(attacker, defender);
        Assert.AreEqual(0f, resolver.GetOrCreateState(2).Balance);
        Assert.AreEqual(10f, resolver.GetOrCreateState(1).Balance);
        defender.isEvading = false;
        resolver.ResolveAttackPair(attacker, defender);
        Assert.AreEqual(10f, resolver.GetOrCreateState(1).Balance);
        Assert.AreEqual(0f, resolver.GetOrCreateState(2).Balance);

        attacker.attackId++;
        resolver.ResolveAttackPair(attacker, defender);
        Assert.AreEqual(15f, resolver.GetOrCreateState(2).Balance);
    }

    [Test]
    public void EvadePunishCanEnterDangerWithoutLaunchingAttacker()
    {
        resolver.ResetCombatant(1, 95f);
        var attacker = Snapshot(1, 0f, true, 99, 0f, 1f);
        var defender = Snapshot(2, .5f, false, 0, 0f, 0f);
        defender.isEvading = true;
        int knockdowns = 0;
        resolver.EventRaised += value =>
        {
            if (value.type == BCombatEventType.Knockdown && value.targetId == 1)
                knockdowns++;
        };

        resolver.ResolveAttackPair(attacker, defender);

        Assert.AreEqual(105f, resolver.GetOrCreateState(1).Balance);
        Assert.IsTrue(resolver.GetOrCreateState(1).IsDangerous);
        Assert.AreEqual(0, knockdowns);
    }

    [Test]
    public void SpeedDifferencesDoNotPushAndProgressResetsForNextGrapple()
    {
        config.grappleSpeedWinsRequired = 2;
        StartDefaultGrapple();
        int pushes = 0;
        resolver.EventRaised += e => { if (e.type == BCombatEventType.GrapplePush) pushes++; };
        resolver.SubmitGrapplePress(1,0f); resolver.SubmitGrapplePress(2,.05f);
        resolver.SubmitGrapplePress(1,.1f); resolver.SubmitGrapplePress(2,.2f);
        Assert.AreEqual(0,pushes);
        Assert.AreEqual(2,resolver.GetGrappleProgress(1).Presses);
        resolver.SubmitGrapplePress(1,.205f);
        Assert.AreEqual(0,pushes);
        Assert.AreEqual(0,resolver.GetGrappleProgress(1).LeaderId);
        resolver.ResetAll();
        Assert.IsFalse(resolver.GetGrappleProgress(1).Active);
    }

    [Test]
    public void HitProducesKnockbackEvent()
    {
        BCombatantSnapshot attacker = Snapshot(1, 2f, true, 1, 1f, 1f);
        BCombatantSnapshot defender = Snapshot(2, 2.5f, false, 0, 0f, 0f);
        BCombatEvent knockback = default;

        resolver.EventRaised += value =>
        {
            if (value.type == BCombatEventType.Knockback)
                knockback = value;
        };

        resolver.ResolveAttackPair(attacker, defender);

        Assert.That(knockback.targetId, Is.EqualTo(2));
        Assert.That(knockback.knockbackDistance, Is.EqualTo(1f).Within(0.001f));
    }

    [Test]
    public void ChargeDoesNotHitBeforeBodiesTouch()
    {
        config.protectionDuration = 0f;
        config.shortBalanceDamage = config.maxBalance;
        config.fullChargeReach = 2f;
        BCombatantSnapshot attacker = Snapshot(1, 0f, true, 1, 0f, 0f);
        BCombatantSnapshot defender = Snapshot(2, 0.5f, false, 0, 0f, 0f);
        resolver.ResolveAttackPair(attacker, defender);
        BCombatantState target = resolver.GetOrCreateState(2);
        Assert.That(target.IsDangerous, Is.True);

        attacker.attackId = 2;
        attacker.attackKind = BAttackKind.Charge;
        attacker.attackStrength = 1f;
        defender.position.x = 0.75f;
        int hits = 0, knockdowns = 0;
        resolver.EventRaised += value =>
        {
            if (value.type == BCombatEventType.Hit) hits++;
            if (value.type == BCombatEventType.Knockdown) knockdowns++;
        };

        resolver.ResolveAttackPair(attacker, defender);

        Assert.That(target.Balance, Is.EqualTo(config.maxBalance));
        Assert.That(target.IsDefeated, Is.False);
        Assert.That(hits, Is.Zero);
        Assert.That(knockdowns, Is.Zero);
    }

    [Test]
    public void AttackHitsWhenBodiesTouch()
    {
        BCombatantSnapshot attacker = Snapshot(1, 0f, true, 1, 1f, 1f);
        BCombatantSnapshot defender = Snapshot(2, 0.5f, false, 0, 0f, 0f);

        resolver.ResolveAttackPair(attacker, defender);

        Assert.That(resolver.GetOrCreateState(2).Balance, Is.EqualTo(35f).Within(0.001f));
        Assert.That(resolver.GetOrCreateState(2).IsDefeated, Is.False);
    }

    [TestCase(1, 1.15f, true)]
    [TestCase(1, 1.16f, false)]
    [TestCase(2, -1.15f, true)]
    [TestCase(2, -1.16f, false)]
    [TestCase(1, -0.7f, false)]
    [TestCase(2, 0.7f, false)]
    public void ShortPushUsesHandReachAndTargetBodyEdge(int sourceId, float targetX, bool shouldHit)
    {
        var attacker = Snapshot(sourceId, 0f, true, 1, 0f, .9f);
        int targetId = sourceId == 1 ? 2 : 1;
        var defender = Snapshot(targetId, targetX, false, 0, 0f, 0f);

        resolver.ResolveAttackPair(attacker, defender);

        Assert.That(resolver.GetOrCreateState(targetId).Balance,
            Is.EqualTo(shouldHit ? config.shortBalanceDamage : 0f));
    }

    [TestCase(0f)]
    [TestCase(-1f)]
    public void ShortPushStillHitsAtBodyContactWithZeroOrNegativeReach(float reach)
    {
        resolver.ResolveAttackPair(Snapshot(1, 0f, true, 1, 0f, reach),
            Snapshot(2, .5f, false, 0, 0f, 0f));

        Assert.That(resolver.GetOrCreateState(2).Balance, Is.EqualTo(config.shortBalanceDamage));
    }

    [Test]
    public void IncreasingShortPushReachMakesPreviouslyDistantTargetHittableOnce()
    {
        var attacker = Snapshot(1, 0f, true, 1, 0f, .5f);
        var defender = Snapshot(2, 1.1f, false, 0, 0f, 0f);
        resolver.ResolveAttackPair(attacker, defender);
        Assert.That(resolver.GetOrCreateState(2).Balance, Is.Zero);

        attacker.attackReach = .9f;
        resolver.ResolveAttackPair(attacker, defender);
        resolver.ResolveAttackPair(attacker, defender);
        Assert.That(resolver.GetOrCreateState(2).Balance, Is.EqualTo(config.shortBalanceDamage));
    }

    [Test]
    public void ShortPushCanHitChargeBeforeContactWithoutBeingOverpowered()
    {
        var attacker = Snapshot(1, 0f, true, 1, 0f, .9f);
        var defender = Snapshot(2, 1.1f, true, 2, 1f, 10f);

        resolver.ResolveAttackPair(attacker, defender);
        resolver.ResolveAttackPair(defender, attacker);

        Assert.That(resolver.GetOrCreateState(2).Balance, Is.EqualTo(config.shortBalanceDamage));
        Assert.That(resolver.GetOrCreateState(1).Balance, Is.Zero);
    }

    [Test]
    public void ShortPushesOnlyClashWhenBothPlayersAreInReach()
    {
        var left = Snapshot(1, 0f, true, 1, 0f, .5f);
        var right = Snapshot(2, 1.1f, true, 2, 0f, .9f);
        int clashes = 0;
        resolver.EventRaised += value => { if (value.type == BCombatEventType.ClashEven) clashes++; };

        resolver.ResolveAttackPair(left, right);
        resolver.ResolveAttackPair(right, left);

        Assert.That(resolver.GetOrCreateState(1).Balance, Is.EqualTo(config.shortBalanceDamage));
        Assert.That(resolver.GetOrCreateState(2).Balance, Is.Zero);
        Assert.That(clashes, Is.Zero);
    }

    [Test]
    public void CloseStrengthChargeAttacksEnterGrapple()
    {
        BCombatantSnapshot left = Snapshot(1, -0.25f, true, 11, 0.50f, 1f);
        BCombatantSnapshot right = Snapshot(2, 0.25f, true, 22, 0.55f, 1f);

        resolver.ResolveAttackPair(left, right);

        Assert.That(resolver.IsGrappling(1), Is.True);
        Assert.That(resolver.GetOrCreateState(1).Balance, Is.Zero);
        Assert.That(resolver.GetOrCreateState(2).Balance, Is.Zero);
    }

    [Test]
    public void StrongAttackOverpowersWeakAttack()
    {
        BCombatantSnapshot left = Snapshot(1, -0.25f, true, 11, 1f, 1f);
        BCombatantSnapshot right = Snapshot(2, 0.25f, true, 22, 0f, 1f);

        resolver.ResolveAttackPair(left, right);

        Assert.That(resolver.GetOrCreateState(1).Balance, Is.EqualTo(0f).Within(0.001f));
        Assert.That(resolver.GetOrCreateState(2).Balance, Is.EqualTo(35f).Within(0.001f));
    }

    [Test]
    public void ReleasedChargeKeepsAdvantageAgainstShortPush()
    {
        BCombatantSnapshot left = Snapshot(1, -0.25f, true, 11, 0.05f, 1f);
        BCombatantSnapshot right = Snapshot(2, 0.25f, true, 22, 0f, 1f);

        resolver.ResolveAttackPair(left, right);

        Assert.That(resolver.GetOrCreateState(1).Balance, Is.Zero);
        Assert.That(resolver.GetOrCreateState(2).Balance, Is.EqualTo(16f).Within(0.001f));
    }

    [Test]
    public void RetreatDoesNotGrantDamageReduction()
    {
        BCombatantSnapshot defender = Snapshot(2, 2.5f, false, 0, 0f, 0f);
        defender.retreatStartedThisFrame = true;
        resolver.Tick(0f, defender);

        BCombatantSnapshot attacker = Snapshot(1, 2f, true, 1, 1f, 1f);
        resolver.ResolveAttackPair(attacker, defender);

        Assert.That(resolver.GetOrCreateState(2).Balance, Is.EqualTo(35f).Within(0.001f));
    }

    [Test]
    public void RetreatDoesNotGrantProtectionOrConsumeTheSameAttackTwice()
    {
        BCombatantSnapshot defender = Snapshot(2, 2.5f, false, 0, 0f, 0f);
        defender.retreatStartedThisFrame = true;
        resolver.Tick(0f, defender);

        BCombatantSnapshot attacker = Snapshot(1, 2f, true, 1, 1f, 1f);
        resolver.ResolveAttackPair(attacker, defender);
        defender.retreatStartedThisFrame = false;
        resolver.ResolveAttackPair(attacker, defender);

        Assert.That(resolver.GetOrCreateState(2).Balance, Is.EqualTo(35f).Within(0.001f));
    }

    [Test]
    public void DangerousBalanceTriggersBigLaunchButDoesNotDefeat()
    {
        resolver.ResetCombatant(2, 85f);
        BCombatantSnapshot attacker = Snapshot(1, 2f, true, 1, 0f, 1f);
        BCombatantSnapshot defender = Snapshot(2, 2.5f, false, 0, 0f, 0f);

        resolver.ResolveAttackPair(attacker, defender);

        Assert.That(resolver.GetOrCreateState(2).IsDangerous, Is.True);
        Assert.That(resolver.GetOrCreateState(2).IsDefeated, Is.False);

        attacker.attackId = 2;
        // Let the public simulation clock expire hit protection instead of mutating internal state.
        resolver.Tick(0.3f, defender);
        int bigLaunches = 0;
        resolver.EventRaised += value =>
        {
            if (value.type == BCombatEventType.Knockdown && value.targetId == 2)
                bigLaunches++;
        };
        resolver.ResolveAttackPair(attacker, defender);

        Assert.That(resolver.GetOrCreateState(2).Balance, Is.EqualTo(115f));
        Assert.That(resolver.GetOrCreateState(2).IsDangerous, Is.True);
        Assert.That(resolver.GetOrCreateState(2).IsDefeated, Is.False);
        Assert.That(bigLaunches, Is.EqualTo(1));
    }

    [Test]
    public void DangerousRangeIs100Through120AndRecoveryBelow100RestoresNormalHits()
    {
        config.balanceRecoveryDelay = 1.5f;
        config.balanceRecoverySpeed = 20f;
        config.protectionDuration = 0f;
        resolver.ResetCombatant(2, 110f);
        BCombatantState target = resolver.GetOrCreateState(2);
        int launches = 0;
        int normalKnockbacks = 0;
        resolver.EventRaised += value =>
        {
            if (value.type == BCombatEventType.Knockdown && value.targetId == 2)
                launches++;
            if (value.type == BCombatEventType.Knockback && value.targetId == 2)
                normalKnockbacks++;
        };

        BCombatantSnapshot attacker = Snapshot(1, 2f, true, 1, 0f, 1f);
        BCombatantSnapshot defender = Snapshot(2, 2.5f, false, 0, 0f, 0f);
        resolver.ResolveAttackPair(attacker, defender);
        Assert.That(target.Balance, Is.EqualTo(120f));
        Assert.That(target.IsDangerous, Is.True);
        Assert.That(launches, Is.EqualTo(1));

        resolver.Tick(1f, defender);
        Assert.That(target.Balance, Is.EqualTo(120f));
        resolver.Tick(1.1f, defender);
        Assert.That(target.Balance, Is.EqualTo(98f).Within(0.001f));
        Assert.That(target.IsDangerous, Is.False);
        resolver.Tick(0.7f, defender);
        Assert.That(target.Balance, Is.EqualTo(84f).Within(0.001f));
        Assert.That(target.IsDangerous, Is.False);

        attacker.attackId = 2;
        resolver.ResolveAttackPair(attacker, defender);
        Assert.That(target.Balance, Is.EqualTo(99f).Within(0.001f));
        Assert.That(target.IsDangerous, Is.False);
        Assert.That(launches, Is.EqualTo(1));
        Assert.That(normalKnockbacks, Is.EqualTo(1));
    }

    [Test]
    public void ForwardMovementPushesDangerousAndSafeOpponentWithoutHitReaction()
    {
        resolver.ResetCombatant(2, 100f);
        BCombatantSnapshot left = Snapshot(1, 0f, false, 0, 0f, 0f);
        BCombatantSnapshot right = Snapshot(2, 0.25f, false, 0, 0f, 0f);
        left.forwardMoveActive = true;
        int pushes = 0;
        int hitReactions = 0;
        resolver.EventRaised += value =>
        {
            if ((value.type == BCombatEventType.Knockdown || value.type == BCombatEventType.Knockback) &&
                value.targetId == 2) hitReactions++;
            if (value.type == BCombatEventType.BodyPush && value.targetId == 2) pushes++;
        };

        resolver.TryResolveBodyBlock(left, right, out _);
        Assert.That(pushes, Is.EqualTo(1));
        Assert.That(hitReactions, Is.Zero);
        Assert.That(resolver.GetOrCreateState(2).Balance, Is.EqualTo(100f));

        resolver.ResetCombatant(2, 99f);
        right.position.x = 1f;
        resolver.TryResolveBodyBlock(left, right, out _);
        right.position.x = 0.25f;
        resolver.TryResolveBodyBlock(left, right, out _);
        Assert.That(hitReactions, Is.Zero);
        Assert.That(pushes, Is.EqualTo(2));
        Assert.That(resolver.GetOrCreateState(2).Balance, Is.EqualTo(99f));
    }

    [Test]
    public void DangerousForwardCollisionStillStartsGrapple()
    {
        resolver.ResetCombatant(1, 100f);
        resolver.ResetCombatant(2, 99f);
        BCombatantSnapshot left = Snapshot(1, 0f, false, 0, 0f, 0f);
        BCombatantSnapshot right = Snapshot(2, 0.25f, false, 0, 0f, 0f);
        left.forwardMoveActive = true;
        right.forwardMoveActive = true;
        int launchCount = 0;
        resolver.EventRaised += value =>
        {
            if (value.type == BCombatEventType.Knockdown)
                launchCount++;
        };

        resolver.TryResolveBodyBlock(left, right, out _);

        Assert.That(resolver.IsGrappling(1), Is.True);
        Assert.That(launchCount, Is.Zero);
    }

    [Test]
    public void DangerousChargeCollisionStillStartsGrapple()
    {
        resolver.ResetCombatant(1, 100f);
        BCombatantSnapshot left = Snapshot(1, -0.25f, true, 11, 0.5f, 1f);
        BCombatantSnapshot right = Snapshot(2, 0.25f, true, 22, 0.5f, 1f);
        int launchCount = 0;
        resolver.EventRaised += value =>
        {
            if (value.type == BCombatEventType.Knockdown)
                launchCount++;
        };

        resolver.ResolveAttackPair(left, right);

        Assert.That(resolver.IsGrappling(1), Is.True);
        Assert.That(launchCount, Is.Zero);
        Assert.That(resolver.GetOrCreateState(1).IsDefeated, Is.False);
    }

    [Test]
    public void FirstPlayerToPressThresholdLaunchesOpponentAndEndsGrapple()
    {
        config.grapplePressesToLaunch = 3;
        config.grappleBalancePerSecond = 0f;
        config.grapplePushedBalanceBonusPerSecond = 0f;
        resolver.ResetCombatant(2, 90f);
        StartDefaultGrapple();
        BCombatEvent launch = default;
        resolver.EventRaised += value =>
        {
            if (value.type == BCombatEventType.Knockdown)
                launch = value;
        };

        Assert.That(resolver.SubmitGrapplePress(1, 0f), Is.True);
        Assert.That(resolver.SubmitGrapplePress(1, 0.05f), Is.True);
        Assert.That(resolver.IsGrappling(1), Is.True);
        Assert.That(resolver.SubmitGrapplePress(1, 0.1f), Is.True);

        Assert.That(resolver.IsGrappling(1), Is.False);
        Assert.That(launch.sourceId, Is.EqualTo(1));
        Assert.That(launch.targetId, Is.EqualTo(2));
        Assert.That(launch.knockbackDistance, Is.EqualTo(config.grappleFullLaunchDistance));
        Assert.That(resolver.GetOrCreateState(2).Balance, Is.EqualTo(110f));
        Assert.That(resolver.GetOrCreateState(2).IsDangerous, Is.True);
        Assert.That(resolver.GetOrCreateState(2).IsDefeated, Is.False);
    }

    [TestCase(50f, 48f, false)]
    [TestCase(100f, 98f, true)]
    public void BalanceRecoversAfterDisengagementDelay(float initialBalance, float expectedBalance, bool wasDangerous)
    {
        config.balanceRecoveryDelay = 0.2f;
        config.balanceRecoverySpeed = 10f;
        resolver.ResetCombatant(2, initialBalance);
        BCombatantState state = resolver.GetOrCreateState(2);
        Assert.That(state.IsDangerous, Is.EqualTo(wasDangerous));
        BCombatantSnapshot defender = Snapshot(2, 0f, false, 0, 0f, 0f);

        resolver.Tick(0.1f, defender);
        Assert.That(state.Balance, Is.EqualTo(initialBalance));
        resolver.Tick(0.1f, defender);
        resolver.Tick(0.1f, defender);

        Assert.That(state.Balance, Is.EqualTo(expectedBalance).Within(0.001f));
        Assert.That(state.IsDangerous, Is.False);
    }

    [TestCase(1)]
    [TestCase(2)]
    public void TenPressesLaunchExactlyOneOpponentDespiteCompetingInputs(int winner)
    {
        config.grapplePressesToLaunch = 10;
        config.grappleBalancePerSecond = 0f;
        StartDefaultGrapple();
        var launches = new List<BCombatEvent>();
        int pushes = 0;
        resolver.EventRaised += e =>
        {
            if (e.type == BCombatEventType.Knockdown) launches.Add(e);
            if (e.type == BCombatEventType.GrapplePush) pushes++;
        };
        int loser = 3 - winner;
        for (int i = 0; i < 9; i++)
        {
            resolver.SubmitGrapplePress(winner, i * 0.5f);
            resolver.SubmitGrapplePress(loser, i * 0.5f + (i % 2 == 0 ? 0.3f : 0.05f));
            Assert.That(resolver.IsGrappling(winner), Is.True);
            Assert.That(pushes, Is.Zero);
        }
        Assert.That(resolver.GetGrappleProgress(winner).Presses, Is.EqualTo(9));
        Assert.That(launches, Is.Empty);
        resolver.SubmitGrapplePress(winner, 5f);
        Assert.That(resolver.SubmitGrapplePress(loser, 5f), Is.False);
        Assert.That(launches.Count, Is.EqualTo(1));
        Assert.That(launches[0].sourceId, Is.EqualTo(winner));
        Assert.That(launches[0].targetId, Is.EqualTo(loser));
        Assert.That(resolver.IsGrappling(winner), Is.False);
    }
    [Test]
    public void BalanceDoesNotRecoverWhileCharacterIsDefeated()
    {
        config.balanceRecoveryDelay = 0f;
        resolver.ResetCombatant(2, 105f);
        BCombatantSnapshot defeated = Snapshot(2, 0f, false, 0, 0f, 0f);
        defeated.actionState = BActionState.Defeated;

        resolver.Tick(5f, defeated);

        BCombatantState state = resolver.GetOrCreateState(2);
        Assert.That(state.Balance, Is.EqualTo(105f).Within(0.001f));
        Assert.That(state.IsDangerous, Is.True);
    }

    [Test]
    public void SameAttackCannotHitSameTargetTwice()
    {
        BCombatantSnapshot attacker = Snapshot(1, 2f, true, 99, 0f, 1f);
        BCombatantSnapshot defender = Snapshot(2, 2.5f, false, 0, 0f, 0f);

        resolver.ResolveAttackPair(attacker, defender);
        resolver.ResolveAttackPair(attacker, defender);

        Assert.That(resolver.GetOrCreateState(2).Balance, Is.EqualTo(15f).Within(0.001f));
    }

    [Test]
    public void OverlappingBodiesProduceBlockSeparationWithoutDamage()
    {
        BCombatantSnapshot left = Snapshot(1, 0f, false, 0, 0f, 0f);
        BCombatantSnapshot right = Snapshot(2, 0.25f, false, 0, 0f, 0f);

        bool blocked = resolver.TryResolveBodyBlock(left, right, out float separation);

        Assert.That(blocked, Is.True);
        Assert.That(separation, Is.EqualTo(0.25f).Within(0.001f));
        Assert.That(resolver.GetOrCreateState(1).Balance, Is.Zero);
        Assert.That(resolver.GetOrCreateState(2).Balance, Is.Zero);
    }

    [Test]
    public void TwoForwardMovingPlayersEnterGrapple()
    {
        BCombatantSnapshot left = Snapshot(1, 0f, false, 0, 0f, 0f);
        BCombatantSnapshot right = Snapshot(2, 0.25f, false, 0, 0f, 0f);
        left.forwardMoveActive = true;
        right.forwardMoveActive = true;
        BCombatEvent started = default;
        resolver.EventRaised += value =>
        {
            if (value.type == BCombatEventType.GrappleStarted)
                started = value;
        };

        resolver.TryResolveBodyBlock(left, right, out _);

        Assert.That(resolver.IsGrappling(1), Is.True);
        Assert.That(resolver.IsGrappling(2), Is.True);
        Assert.That(started.sourceId, Is.EqualTo(1));
        Assert.That(started.targetId, Is.EqualTo(2));
    }

    [Test]
    public void SlowerGrapplePlayerIsNotPushedAfterResponseWindow()
    {
        BCombatantSnapshot left = Snapshot(1, 0f, false, 0, 0f, 0f);
        BCombatantSnapshot right = Snapshot(2, 0.25f, false, 0, 0f, 0f);
        left.forwardMoveActive = true;
        right.forwardMoveActive = true;
        resolver.TryResolveBodyBlock(left, right, out _);
        BCombatEvent push = default;
        resolver.EventRaised += value =>
        {
            if (value.type == BCombatEventType.GrapplePush)
                push = value;
        };

        Assert.That(resolver.SubmitGrapplePress(1, 0f), Is.True);
        resolver.TickGrapple(0.3f);

        Assert.That(push, Is.EqualTo(default(BCombatEvent)));
        Assert.That(resolver.IsGrappling(1), Is.True);
    }

    [Test]
    public void EqualGrapplePressSpeedsDoNotPushImmediately()
    {
        BCombatantSnapshot left = Snapshot(1, 0f, false, 0, 0f, 0f);
        BCombatantSnapshot right = Snapshot(2, 0.25f, false, 0, 0f, 0f);
        left.forwardMoveActive = true;
        right.forwardMoveActive = true;
        resolver.TryResolveBodyBlock(left, right, out _);

        resolver.SubmitGrapplePress(1, 0f);
        resolver.SubmitGrapplePress(2, 0.1f);
        resolver.SubmitGrapplePress(1, 0.2f);
        resolver.SubmitGrapplePress(2, 0.3f);
        resolver.TickGrapple(0.4f);

        Assert.That(resolver.IsGrappling(1), Is.True);
        Assert.That(resolver.IsGrappling(2), Is.True);
    }

    [Test]
    public void OnlyOneForwardMoverDoesNotEnterGrapple()
    {
        BCombatantSnapshot left = Snapshot(1, 0f, false, 0, 0f, 0f);
        BCombatantSnapshot right = Snapshot(2, 0.25f, false, 0, 0f, 0f);
        left.forwardMoveActive = true;

        resolver.TryResolveBodyBlock(left, right, out _);

        Assert.That(resolver.IsGrappling(1), Is.False);
        Assert.That(resolver.IsGrappling(2), Is.False);
    }

    [Test]
    public void EqualSpeedGrapplePressesKeepTheGrappleAlive()
    {
        StartDefaultGrapple();

        resolver.SubmitGrapplePress(1, 0f);
        resolver.SubmitGrapplePress(2, 0.1f);
        resolver.SubmitGrapplePress(1, 0.2f);
        resolver.SubmitGrapplePress(2, 0.3f);
        resolver.TickGrapple(0.4f);

        Assert.That(resolver.IsGrappling(1), Is.True);
        Assert.That(resolver.IsGrappling(2), Is.True);
    }

    [Test]
    public void FasterGrapplePressSpeedDoesNotPushTheSlowerPlayer()
    {
        StartDefaultGrapple();
        BCombatEvent push = default;
        resolver.EventRaised += value =>
        {
            if (value.type == BCombatEventType.GrapplePush)
                push = value;
        };

        resolver.SubmitGrapplePress(1, 0f);
        resolver.SubmitGrapplePress(2, 0.05f);
        resolver.SubmitGrapplePress(1, 0.1f);
        resolver.SubmitGrapplePress(2, 0.2f);

        Assert.That(push, Is.EqualTo(default(BCombatEvent)));
        Assert.That(resolver.IsGrappling(1), Is.True);
    }

    [Test]
    public void NeitherGrapplePushesPlayersForSpeedDifferences()
    {
        StartDefaultGrapple();
        List<int> leaders = new List<int>();
        resolver.EventRaised += value =>
        {
            if (value.type != BCombatEventType.GrapplePush)
                return;
            leaders.Add(value.sourceId);
        };

        resolver.SubmitGrapplePress(1, 0f);
        resolver.SubmitGrapplePress(2, 0.05f);
        resolver.SubmitGrapplePress(1, 0.1f);
        resolver.SubmitGrapplePress(2, 0.2f);
        Assert.That(resolver.IsGrappling(1), Is.True);
        resolver.EndGrappleIfSeparated(
            Snapshot(1, 0f, false, 0, 0f, 0f),
            Snapshot(2, 1.05f, false, 0, 0f, 0f));
        Assert.That(resolver.IsGrappling(1), Is.False);

        StartDefaultGrapple();
        resolver.SubmitGrapplePress(2, 1f);
        resolver.SubmitGrapplePress(1, 1.05f);
        resolver.SubmitGrapplePress(2, 1.1f);
        resolver.SubmitGrapplePress(1, 1.25f);

        Assert.That(leaders, Is.Empty);
        Assert.That(resolver.IsGrappling(1), Is.True);
    }

    [Test]
    public void AttackAfterGrappleSeparationCanStillKnockDownDangerousOpponent()
    {
        config.shortBalanceDamage = 50f;
        config.protectionDuration = 0f;
        config.balanceRecoveryDelay = 100f;
        config.grappleBalancePerSecond = 0f;
        config.grapplePushedBalanceBonusPerSecond = 0f;
        StartDefaultGrapple();
        resolver.SubmitGrapplePress(1, 0f);
        resolver.SubmitGrapplePress(2, 0.05f);
        resolver.SubmitGrapplePress(1, 0.1f);
        resolver.SubmitGrapplePress(2, 0.2f);

        BCombatantSnapshot attack = Snapshot(1, 0f, true, 1, 0f, 0.9f);
        BCombatantSnapshot target = Snapshot(2, 0.5f, false, 0, 0f, 0f);

        resolver.EndGrappleIfSeparated(
            Snapshot(1, 0f, false, 0, 0f, 0f),
            Snapshot(2, 1.05f, false, 0, 0f, 0f));
        Assert.That(resolver.IsGrappling(1), Is.False);

        resolver.ResolveAttackPair(attack, target);
        Assert.That(resolver.GetOrCreateState(2).Balance, Is.EqualTo(50f));

        attack.attackId = 2;
        resolver.ResolveAttackPair(attack, target);
        Assert.That(resolver.GetOrCreateState(2).IsDangerous, Is.True);

        attack.attackId = 3;
        resolver.ResolveAttackPair(attack, target);

        Assert.That(resolver.IsGrappling(1), Is.False);
        Assert.That(resolver.GetOrCreateState(2).IsDefeated, Is.False);
    }

    [Test]
    public void GrappleEndsWhenBodiesSeparateAndCanStartAgainOnContact()
    {
        StartDefaultGrapple();
        resolver.SubmitGrapplePress(1, 0f);
        resolver.SubmitGrapplePress(2, 0.05f);
        resolver.SubmitGrapplePress(1, 0.1f);
        resolver.SubmitGrapplePress(2, 0.2f);
        resolver.EndGrappleIfSeparated(
            Snapshot(1, 0f, false, 0, 0f, 0f),
            Snapshot(2, 1.05f, false, 0, 0f, 0f));
        Assert.That(resolver.IsGrappling(1), Is.False);

        BCombatantSnapshot left = Snapshot(1, 0f, false, 0, 0f, 0f);
        BCombatantSnapshot right = Snapshot(2, 0.25f, false, 0, 0f, 0f);
        left.forwardMoveActive = true;
        right.forwardMoveActive = true;
        resolver.TryResolveBodyBlock(left, right, out _);
        Assert.That(resolver.IsGrappling(1), Is.True);
        Assert.That(resolver.IsGrappling(2), Is.True);
    }

    [Test]
    public void SingleForwardMoverPushesOpponentInsteadOfEnteringGrapple()
    {
        BCombatantSnapshot left = Snapshot(1, 0f, false, 0, 0f, 0f);
        BCombatantSnapshot right = Snapshot(2, 0.25f, false, 0, 0f, 0f);
        left.forwardMoveActive = true;
        BCombatEvent push = default;
        resolver.EventRaised += value =>
        {
            if (value.type == BCombatEventType.BodyPush)
                push = value;
        };

        resolver.TryResolveBodyBlock(left, right, out _);

        Assert.That(resolver.IsGrappling(1), Is.False);
        Assert.That(push.sourceId, Is.EqualTo(1));
        Assert.That(push.targetId, Is.EqualTo(2));
        Assert.That(push.directionSign, Is.EqualTo(1));
        Assert.That(push.knockbackDistance, Is.EqualTo(config.singleMoverPushDistance).Within(0.001f));
        Assert.That(resolver.GetOrCreateState(1).Balance, Is.Zero);
        Assert.That(resolver.GetOrCreateState(1).IsDefeated, Is.False);
        Assert.That(resolver.GetOrCreateState(2).Balance, Is.Zero);
        Assert.That(resolver.GetOrCreateState(2).IsDefeated, Is.False);
    }

    [Test]
    public void RightSideForwardMoverPushesOpponentToTheLeft()
    {
        BCombatantSnapshot left = Snapshot(1, 0f, false, 0, 0f, 0f);
        BCombatantSnapshot right = Snapshot(2, 0.25f, false, 0, 0f, 0f);
        right.forwardMoveActive = true;
        BCombatEvent push = default;
        resolver.EventRaised += value =>
        {
            if (value.type == BCombatEventType.BodyPush)
                push = value;
        };

        resolver.TryResolveBodyBlock(left, right, out _);

        Assert.That(push.sourceId, Is.EqualTo(2));
        Assert.That(push.targetId, Is.EqualTo(1));
        Assert.That(push.directionSign, Is.EqualTo(-1));
    }

    [Test]
    public void LateResponseDoesNotPushOpponent()
    {
        StartDefaultGrapple();
        BCombatEvent push = default;
        resolver.EventRaised += value =>
        {
            if (value.type == BCombatEventType.GrapplePush)
                push = value;
        };

        resolver.SubmitGrapplePress(1, 0f);

        Assert.That(resolver.SubmitGrapplePress(2, 0.3f), Is.True);
        Assert.That(push, Is.EqualTo(default(BCombatEvent)));
        Assert.That(resolver.IsGrappling(1), Is.True);
    }

    [Test]
    public void EqualSpeedGrappleContinuesUntilRetreatOrFullBalance()
    {
        StartDefaultGrapple();
        bool pushed = false;
        resolver.EventRaised += value =>
        {
            if (value.type == BCombatEventType.GrapplePush)
                pushed = true;
        };

        resolver.TickGrapple(1f);

        Assert.That(resolver.IsGrappling(1), Is.True);
        Assert.That(pushed, Is.False);
    }

    [Test]
    public void GrappleBuildsBalanceOverTime()
    {
        StartDefaultGrapple();
        resolver.TickGrapple(0f);
        resolver.TickGrapple(0.5f);

        Assert.That(resolver.GetOrCreateState(1).Balance, Is.EqualTo(1.5f).Within(0.001f));
        Assert.That(resolver.GetOrCreateState(2).Balance, Is.EqualTo(1.5f).Within(0.001f));
    }

    [Test]
    public void SingleGrappleRetreatStaggersOpponentAndEndsGrapple()
    {
        StartDefaultGrapple();
        BCombatEvent stagger = default;
        resolver.EventRaised += value =>
        {
            if (value.type == BCombatEventType.GrappleStagger)
                stagger = value;
        };

        resolver.SubmitGrappleRetreat(1, 0f);
        resolver.TickGrapple(0.2f);

        Assert.That(resolver.IsGrappling(1), Is.False);
        Assert.That(stagger.sourceId, Is.EqualTo(1));
        Assert.That(stagger.targetId, Is.EqualTo(2));
        Assert.That(resolver.GetOrCreateState(2).Balance, Is.EqualTo(15f).Within(0.001f));
    }

    [Test]
    public void SimultaneousGrappleRetreatEscapesWithoutStagger()
    {
        StartDefaultGrapple();
        int escapeCount = 0;
        int staggerCount = 0;
        resolver.EventRaised += value =>
        {
            if (value.type == BCombatEventType.GrappleEscape)
                escapeCount++;
            if (value.type == BCombatEventType.GrappleStagger)
                staggerCount++;
        };

        Assert.That(resolver.SubmitGrappleRetreat(1, 0f), Is.True);
        Assert.That(resolver.SubmitGrappleRetreat(2, 0.05f), Is.True);

        Assert.That(resolver.IsGrappling(1), Is.False);
        Assert.That(escapeCount, Is.EqualTo(1));
        Assert.That(staggerCount, Is.Zero);
    }

    [Test]
    public void GrappleReachingMaxBalanceBigLaunchesOnlyPlayerWhoFillsFirst()
    {
        config.maxBalance = 10f;
        config.grappleBalancePerSecond = 8f;
        StartDefaultGrapple();
        BCombatEvent knockdown = default;
        resolver.EventRaised += value =>
        {
            if (value.type == BCombatEventType.Knockdown)
                knockdown = value;
        };

        resolver.SubmitGrapplePress(1, 0f);
        resolver.TickGrapple(0.3f);
        resolver.TickGrapple(1.2f);

        Assert.That(resolver.IsGrappling(1), Is.False);
        Assert.That(resolver.GetOrCreateState(2).IsDefeated, Is.False);
        Assert.That(resolver.GetOrCreateState(1).IsDefeated, Is.False);
        Assert.That(resolver.GetOrCreateState(2).Balance, Is.EqualTo(10f));
        Assert.That(resolver.GetOrCreateState(2).IsDangerous, Is.True);
        Assert.That(knockdown.sourceId, Is.EqualTo(1));
        Assert.That(knockdown.targetId, Is.EqualTo(2));
    }

    [Test]
    public void GrappleFullBalanceAtTheSameTimeEndsWithoutDefeat()
    {
        config.maxBalance = 10f;
        config.grappleBalancePerSecond = 8f;
        StartDefaultGrapple();
        int bigLaunchCount = 0;
        resolver.EventRaised += value =>
        {
            if (value.type == BCombatEventType.Knockdown)
                bigLaunchCount++;
        };

        resolver.TickGrapple(0f);
        resolver.TickGrapple(2f);

        Assert.That(resolver.IsGrappling(1), Is.False);
        Assert.That(resolver.GetOrCreateState(1).IsDefeated, Is.False);
        Assert.That(resolver.GetOrCreateState(2).IsDefeated, Is.False);
        Assert.That(bigLaunchCount, Is.EqualTo(2));
    }

    [Test]
    public void DBodyCollisionDoesNotReplaceWAttackResolution()
    {
        BCombatantSnapshot left = Snapshot(1, 0f, false, 0, 0f, 0f);
        BCombatantSnapshot right = Snapshot(2, 0.25f, false, 0, 0f, 0f);
        left.forwardMoveActive = true;
        right.forwardMoveActive = false;
        resolver.TryResolveBodyBlock(left, right, out _);

        BCombatantSnapshot wAttacker = Snapshot(1, 2f, true, 100, 1f, 1f);
        BCombatantSnapshot target = Snapshot(2, 2.5f, false, 0, 0f, 0f);
        resolver.ResolveAttackPair(wAttacker, target);

        Assert.That(resolver.GetOrCreateState(2).Balance, Is.EqualTo(35f).Within(0.001f));
    }

    [Test]
    public void WChargeCollisionStartsGrappleWithoutDMovement()
    {
        BCombatantSnapshot left = Snapshot(1, -0.25f, true, 11, 0.5f, 1f);
        BCombatantSnapshot right = Snapshot(2, 0.25f, true, 22, 0.55f, 1f);

        resolver.ResolveAttackPair(left, right);

        Assert.That(resolver.IsGrappling(1), Is.True);
        Assert.That(resolver.GetOrCreateState(1).Balance, Is.Zero);
    }

    [Test]
    public void WAttackIsBlockedWhileDForwardMovementIsActive()
    {
        BCombatantSnapshot attacker = Snapshot(1, 2f, true, 1, 1f, 1f);
        BCombatantSnapshot defender = Snapshot(2, 2.5f, false, 0, 0f, 0f);
        attacker.forwardMoveActive = true;

        resolver.ResolveAttackPair(attacker, defender);

        Assert.That(resolver.GetOrCreateState(2).Balance, Is.Zero);
    }

    private void StartDefaultGrapple()
    {
        BCombatantSnapshot left = Snapshot(1, 0f, false, 0, 0f, 0f);
        BCombatantSnapshot right = Snapshot(2, 0.25f, false, 0, 0f, 0f);
        left.forwardMoveActive = true;
        right.forwardMoveActive = true;
        Assert.That(resolver.TryResolveBodyBlock(left, right, out _), Is.True);
        Assert.That(resolver.IsGrappling(1), Is.True);
    }

    private static BCombatantSnapshot Snapshot(
        int id,
        float x,
        bool attackActive,
        int attackId,
        float strength,
        float reach)
    {
        return new BCombatantSnapshot
        {
            id = id,
            position = new Vector2(x, 0f),
            bodyRadius = 0.25f,
            facingSign = id == 1 ? 1 : -1,
            actionState = attackActive ? BActionState.Attacking : BActionState.Standing,
            isStandingStill = !attackActive,
            forwardMoveActive = false,
            attackActive = attackActive,
            attackId = attackId,
            attackKind = strength <= 0f ? BAttackKind.Short : BAttackKind.Charge,
            attackStrength = strength,
            attackReach = reach
        };
    }
}
