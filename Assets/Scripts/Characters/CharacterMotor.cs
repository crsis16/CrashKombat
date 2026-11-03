using UnityEngine;

namespace CrashKombat.Characters
{
    [RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D))]
    public sealed class CharacterMotor : MonoBehaviour
    {
        private Rigidbody2D body;
        public ICharacterMotionConstraint Constraint { get; set; }
        public Vector2 Position => Body.position;
        public Bounds BodyBounds => GetComponent<BoxCollider2D>().bounds;
        private Rigidbody2D Body => body ? body : body = GetComponent<Rigidbody2D>();

        private void Awake()
        {
            Body.bodyType = RigidbodyType2D.Kinematic;
            Body.gravityScale = 0; Body.freezeRotation = true;
            Body.interpolation = RigidbodyInterpolation2D.None;
            // B installs a motion constraint; this trigger is a stable query shape, not a physics solver.
            GetComponent<BoxCollider2D>().isTrigger = true;
        }

        public Vector2 Apply(CharacterActor actor, Vector2 proposed)
        {
            Vector2 resolved = Constraint == null ? proposed : Constraint.Constrain(actor, Body.position, proposed);
            // Position assignment is intentional: the same executor supports paused debug single steps.
            Body.position = resolved; return resolved;
        }

        public void Teleport(Vector2 position) { Body.velocity = Vector2.zero; Body.position = position; }
    }
}
