using System.Reflection;
using CrashKombat.Combat;
using NUnit.Framework;
using UnityEngine;

namespace CrashKombat.Characters.Tests
{
    public class CombatHitFeedbackTests
    {
        private GameObject root;
        private CharacterTuning tuning;
        private BCombatConfig config;
        private CombatCoordinator coordinator;

        private static void Set(object target, string field, object value) => target.GetType()
            .GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);

        private static void Invoke(object target, string method, params object[] args) => target.GetType()
            .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, args);

        private GameObject Child(string name)
        {
            var value = new GameObject(name);
            value.transform.SetParent(root.transform);
            return value;
        }

        private CharacterActor Actor(int id)
        {
            var actor = Child("Player " + id).AddComponent<CharacterActor>();
            actor.Configure(id, tuning, null);
            typeof(CharacterActor).GetProperty("Machine").SetValue(actor,
                new CharacterMachine(id, tuning, new Vector2(id == 1 ? 0 : .8f, 0)));
            return actor;
        }

        [TestCase(1, false, false)]
        [TestCase(1, true, false)]
        [TestCase(1, false, true)]
        [TestCase(1, true, true)]
        [TestCase(2, false, false)]
        [TestCase(2, true, false)]
        [TestCase(2, false, true)]
        [TestCase(2, true, true)]
        public void HitsSelectAttackParticlesAtTargetAnchor(int sourceId, bool charged, bool protectedTarget)
        {
            root = new GameObject("Combat hit feedback test");
            tuning = ScriptableObject.CreateInstance<CharacterTuning>();
            config = ScriptableObject.CreateInstance<BCombatConfig>();
            var first = Actor(1);
            var second = Actor(2);
            var source = sourceId == 1 ? first : second;
            int targetId = sourceId == 1 ? 2 : 1;
            coordinator = new CombatCoordinator(config);
            coordinator.Bind(new[] { first, second });
            if (protectedTarget) typeof(BCombatantState).GetProperty("ProtectionRemaining")
                .SetValue(coordinator.GetState(targetId), 1f);

            var normal = Child("Normal hit").AddComponent<ParticleSystem>();
            var dash = Child("Dash hit").AddComponent<ParticleSystem>();
            var anchor = Child("Target anchor").transform;
            anchor.position = new Vector3(targetId * 2, 3, 0);
            var feedback = Child("Feedback").AddComponent<CombatFeelFeedback>();
            Set(feedback, "hitParticles", normal);
            Set(feedback, "chargedHitParticles", dash);
            Set(feedback, targetId == 1 ? "player1HitAnchor" : "player2HitAnchor", anchor);
            Invoke(feedback, "OnEnable");
            bool hitReceived = false;
            coordinator.CombatEvent += value =>
            {
                if (value.type == BCombatEventType.Hit || value.type == BCombatEventType.ProtectedContact)
                {
                    hitReceived = true;
                    Assert.AreEqual(charged, value.isChargedAttack);
                    Assert.AreEqual(CharacterState.Recovering, source.Machine.State);
                }
                Invoke(feedback, "OnCombatEvent", value);
            };

            double releaseAt = charged ? tuning.fullChargeTime : .05;
            source.Machine.Step(0, new[] {
                new CharacterInputEvent(CharacterButton.Attack, true, 0),
                new CharacterInputEvent(CharacterButton.Attack, false, releaseAt)
            }, releaseAt);
            if (!charged) source.Machine.Step(tuning.pushStartup + .001f);
            coordinator.BeginStep(.02f);
            coordinator.ResolveStep(.02f);
            Invoke(feedback, "LateUpdate");

            Assert.IsTrue(hitReceived);
            Assert.AreEqual(!charged, normal.isPlaying);
            Assert.AreEqual(charged, dash.isPlaying);
            Assert.AreEqual(anchor.position, (charged ? dash : normal).transform.position);
        }

        [TestCase(1)]
        [TestCase(2)]
        public void IncreasingPushReachWorksForEitherPlayerAgainstDistantCharge(int sourceId)
        {
            root = new GameObject("Push reach integration test");
            tuning = ScriptableObject.CreateInstance<CharacterTuning>();
            config = ScriptableObject.CreateInstance<BCombatConfig>();
            tuning.pushReach = .5f;
            var first = Actor(1);
            var second = Actor(2);
            second.Machine.CommitPosition(new Vector2(1.2f, 0f));
            var source = sourceId == 1 ? first : second;
            var target = sourceId == 1 ? second : first;
            coordinator = new CombatCoordinator(config);
            coordinator.Bind(new[] { first, second });
            source.Machine.Step(0f, new[] {
                new CharacterInputEvent(CharacterButton.Attack, true, 0),
                new CharacterInputEvent(CharacterButton.Attack, false, .05)
            }, .05);
            source.Machine.Step(tuning.pushStartup + .001f);
            target.Machine.Step(0f, new[] {
                new CharacterInputEvent(CharacterButton.Attack, true, 0),
                new CharacterInputEvent(CharacterButton.Attack, false, tuning.fullChargeTime)
            }, tuning.fullChargeTime);

            coordinator.BeginStep(.02f);
            coordinator.ResolveStep(.02f);
            Assert.AreEqual(0f, coordinator.GetState(target.Machine.PlayerId).Balance);

            tuning.pushReach = .9f;
            coordinator.BeginStep(.02f);
            coordinator.ResolveStep(.02f);
            Assert.AreEqual(config.shortBalanceDamage, coordinator.GetState(target.Machine.PlayerId).Balance);
            Assert.AreEqual(0f, coordinator.GetState(sourceId).Balance);
            Assert.AreEqual(CharacterState.Recovering, source.Machine.State);
        }

        [TearDown]
        public void TearDown()
        {
            coordinator?.Dispose();
            if (root) Object.DestroyImmediate(root);
            if (tuning) Object.DestroyImmediate(tuning);
            if (config) Object.DestroyImmediate(config);
        }
    }
}
