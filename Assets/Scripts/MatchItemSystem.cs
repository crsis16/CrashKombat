using System;
using System.Collections.Generic;
using CrashKombat.Characters;
using UnityEngine;

public enum MatchItemType
{
    Gum,
    EnergyDrink,
    WaterGun
}

public sealed class MatchItemSystem : MonoBehaviour
{
    private sealed class Pickup
    {
        public MatchItemType Type;
        public GameObject Root;
        public Vector2 Position;
    }

    private sealed class Effects
    {
        public float GumRemaining;
        public float DrinkRemaining;
        public float WaterRemaining;
    }

    private readonly List<Pickup> pickups = new List<Pickup>();
    private readonly Dictionary<string, Sprite[]> actionFrames = new Dictionary<string, Sprite[]>();
    private CharacterWorld world;
    private CharacterActor[] actors;
    private SpriteRenderer arena;
    private Transform leftBoundary;
    private Transform rightBoundary;
    private readonly Effects[] effects = { new Effects(), new Effects() };
    private float windowDuration;
    private float pickupY;
    private bool spawned;

    public event Action<CharacterActor, MatchItemType> ItemCollected;

    public void Configure(
        CharacterWorld characterWorld,
        CharacterActor player1,
        CharacterActor player2,
        SpriteRenderer arenaRenderer,
        Transform left,
        Transform right)
    {
        world = characterWorld;
        actors = new[] { player1, player2 };
        arena = arenaRenderer;
        leftBoundary = left;
        rightBoundary = right;

        if (!arena)
        {
            foreach (SpriteRenderer candidate in FindObjectsOfType<SpriteRenderer>())
            {
                if (candidate && candidate.gameObject.name.Contains("Arena_Platform"))
                {
                    arena = candidate;
                    break;
                }
            }
        }

        if (!arena)
            Debug.LogWarning("Item system could not find the arena renderer; pickups will use default sorting.");
    }

    public void BeginRound(float roundDuration)
    {
        RemovePickups();
        ClearEffects();
        windowDuration = Mathf.Min(30f, Mathf.Max(0f, roundDuration));
        spawned = false;
    }

    public void Tick(float deltaTime, float timeRemaining)
    {
        if (world == null || actors == null || actors.Length != 2)
            return;

        TickEffects(deltaTime);

        if (!spawned && timeRemaining <= windowDuration)
            SpawnPair();

        if (pickups.Count == 0)
            return;

        for (int i = 0; i < pickups.Count; i++)
        {
            Pickup pickup = pickups[i];
            CharacterActor collector = FindCollector(pickup.Position);
            if (!collector)
                continue;

            pickups.RemoveAt(i);
            if (pickup.Root) Destroy(pickup.Root);
            ItemCollected?.Invoke(collector, pickup.Type);
            return;
        }
    }

    public Sprite[] LoadUseFrames(int playerId, MatchItemType type)
    {
        string itemName = type switch
        {
            MatchItemType.Gum => "Gum",
            MatchItemType.EnergyDrink => "Drink",
            _ => "Water"
        };
        string path = "Items/Actions/P" + playerId + "_" + itemName;
        if (actionFrames.TryGetValue(path, out Sprite[] cached))
            return cached;

        Sprite sourceSprite = Resources.Load<Sprite>(path);
        Texture2D strip = sourceSprite ? sourceSprite.texture : Resources.Load<Texture2D>(path);
        if (!strip || strip.width % 6 != 0)
        {
            Debug.LogError("Item-use spritesheet must contain six horizontal frames: " + path);
            actionFrames[path] = Array.Empty<Sprite>();
            return actionFrames[path];
        }

        int frameWidth = strip.width / 6;
        Sprite[] frames = new Sprite[6];
        for (int i = 0; i < frames.Length; i++)
        {
            frames[i] = Sprite.Create(
                strip,
                new Rect(i * frameWidth, 0, frameWidth, strip.height),
                new Vector2(0.5f, 0.5f),
                365f,
                0,
                SpriteMeshType.Tight);
            frames[i].name = System.IO.Path.GetFileName(path) + "_" + i;
        }
        actionFrames[path] = frames;
        return frames;
    }

    public void Apply(MatchItemType type, int playerId)
    {
        int index = playerId == 1 ? 0 : 1;
        Effects owner = effects[index];
        switch (type)
        {
            case MatchItemType.Gum:
                owner.GumRemaining = 15f;
                break;
            case MatchItemType.EnergyDrink:
                owner.DrinkRemaining = 15f;
                break;
            case MatchItemType.WaterGun:
                effects[1 - index].WaterRemaining = 15f;
                break;
        }
        ApplyModifiers();
    }

    public void EndRound()
    {
        RemovePickups();
        ClearEffects();
        spawned = true;
    }

    public void CloseSpawnWindow()
    {
        spawned = true;
        RemovePickups();
    }

    private void SpawnPair()
    {
        if (spawned)
            return;
        if (!leftBoundary || !rightBoundary)
        {
            Debug.LogError("Cannot spawn items because one or both arena boundaries are missing.");
            return;
        }

        spawned = true;
        float leftFoot = actors[0] && actors[0].Motor
            ? actors[0].Motor.BodyBounds.min.y
            : leftBoundary.position.y;
        float rightFoot = actors[1] && actors[1].Motor
            ? actors[1].Motor.BodyBounds.min.y
            : rightBoundary.position.y;
        pickupY = (leftFoot + rightFoot) * 0.5f + 0.65f;
        float inset = Mathf.Min(1.15f, (rightBoundary.position.x - leftBoundary.position.x) * 0.2f);

        MatchItemType leftType = MakeRandomType();
        MatchItemType rightType = MakeRandomType();
        CreatePickup(leftType, leftBoundary.position.x + inset, pickupY, "Left");
        CreatePickup(rightType, rightBoundary.position.x - inset, pickupY, "Right");
        Debug.Log($"Spawned item pair: left={leftType}, right={rightType}.");
    }

    private static MatchItemType MakeRandomType() => (MatchItemType)UnityEngine.Random.Range(0, 3);

    private void CreatePickup(MatchItemType type, float x, float y, string side)
    {
        string asset = type switch
        {
            MatchItemType.Gum => "Gum",
            MatchItemType.EnergyDrink => "EnergyDrink",
            _ => "WaterGun"
        };
        Sprite sprite = Resources.Load<Sprite>("Items/" + asset);
        if (!sprite)
        {
            Debug.LogError("Missing item sprite: Assets/Resources/Items/" + asset + ".png");
            return;
        }

        GameObject root = new GameObject("ItemPickup_" + side + "_" + type);
        root.transform.position = new Vector3(x, y, 0f);
        root.transform.localScale = Vector3.one * 0.0875f;
        SpriteRenderer renderer = root.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingLayerID = arena ? arena.sortingLayerID : 0;
        renderer.sortingOrder = arena ? arena.sortingOrder + 2 : 0;
        pickups.Add(new Pickup { Type = type, Root = root, Position = root.transform.position });
    }

    private CharacterActor FindCollector(Vector2 pickupPosition)
    {
        CharacterActor nearest = null;
        float nearestDistance = float.PositiveInfinity;
        Vector3 point = pickupPosition;
        foreach (CharacterActor actor in actors)
        {
            if (!actor || !actor.Motor)
                continue;

            Bounds bounds = actor.Motor.BodyBounds;
            bounds.Expand(new Vector3(0.45f, 0.6f, 0f));
            if (!bounds.Contains(point))
                continue;

            float distance = ((Vector2)actor.Motor.Position - pickupPosition).sqrMagnitude;
            if (distance < nearestDistance)
            {
                nearest = actor;
                nearestDistance = distance;
            }
        }
        return nearest;
    }

    private void TickEffects(float deltaTime)
    {
        for (int i = 0; i < effects.Length; i++)
        {
            Effects value = effects[i];
            value.GumRemaining = Mathf.Max(0f, value.GumRemaining - deltaTime);
            value.DrinkRemaining = Mathf.Max(0f, value.DrinkRemaining - deltaTime);
            value.WaterRemaining = Mathf.Max(0f, value.WaterRemaining - deltaTime);
        }
        ApplyModifiers();
    }

    private void ApplyModifiers()
    {
        if (actors == null || actors.Length != 2)
            return;

        for (int i = 0; i < actors.Length; i++)
        {
            CharacterActor actor = actors[i];
            if (!actor) continue;
            actor.OutgoingPushDistanceMultiplier = effects[i].DrinkRemaining > 0f ? 1.5f : 1f;
            actor.IncomingPushDistanceMultiplier = effects[i].GumRemaining > 0f ? 0.3f : 1f;
            actor.InputSource?.SetWaterConfused(effects[i].WaterRemaining > 0f);
        }
    }

    private void ClearEffects()
    {
        for (int i = 0; i < effects.Length; i++)
        {
            effects[i].GumRemaining = 0f;
            effects[i].DrinkRemaining = 0f;
            effects[i].WaterRemaining = 0f;
        }
        ApplyModifiers();
    }

    private void RemovePickups()
    {
        foreach (Pickup pickup in pickups)
            if (pickup.Root) Destroy(pickup.Root);
        pickups.Clear();
    }

    private void OnDestroy()
    {
        foreach (Sprite[] frames in actionFrames.Values)
            foreach (Sprite frame in frames)
                if (frame) Destroy(frame);
    }
}
