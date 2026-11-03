using CrashKombat.Characters;
using UnityEngine;

namespace CrashKombat.CharacterSandbox
{
    public sealed class CharacterDebugGuides : MonoBehaviour
    {
        private CharacterActor actor;
        private LineRenderer body, push, dash, retreat;
        private Material material;
        private void Start()
        {
            actor = GetComponent<CharacterActor>();
            material = new Material(Shader.Find("Sprites/Default"));
            body = Make("Body bounds", new Color(1,1,1,.65f), 5);
            push = Make("Push reach", Color.yellow, 2);
            dash = Make("Dash range", new Color(.25f,.85f,.9f,.55f), 2);
            retreat = Make("Retreat range", new Color(1,.4f,.8f,.65f), 2);
        }
        private LineRenderer Make(string name, Color color, int points)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>(); line.transform.SetParent(transform,false);
            line.sharedMaterial = material; line.startColor = line.endColor = color;
            line.startWidth = line.endWidth = .025f; line.positionCount = points;
            line.useWorldSpace = true; line.sortingOrder = 5; return line;
        }
        private void LateUpdate()
        {
            if (!actor || actor.Machine == null) return;
            var s = actor.Snapshot; var p = (Vector3)s.Position;
            var b = actor.Motor.BodyBounds;
            body.SetPositions(new[] {new Vector3(b.min.x,b.min.y),new Vector3(b.max.x,b.min.y),new Vector3(b.max.x,b.max.y),new Vector3(b.min.x,b.max.y),new Vector3(b.min.x,b.min.y)});
            SetLine(push, p + Vector3.up * .15f, actor.Tuning.pushReach * s.Facing);
            SetLine(dash, p + Vector3.down * .85f, Mathf.Lerp(actor.Tuning.dashMinDistance,actor.Tuning.dashMaxDistance,s.Charge01) * s.Facing);
            SetLine(retreat, p + Vector3.down * .98f, -actor.Tuning.backstepDistance * s.Facing);
        }
        private static void SetLine(LineRenderer line, Vector3 from, float distance)
        { line.SetPosition(0,from); line.SetPosition(1,from + Vector3.right * distance); }
        private void OnDestroy() { if (material) Destroy(material); }
    }
}
