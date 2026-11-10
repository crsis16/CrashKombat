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
    private const float SpawnPadWorldY = 0.26f;
    private const float PickupFloatHeight = 0.95f;

    private sealed class Pickup
    {
        public MatchItemType Type;
        public GameObject Root;
        public GameObject PadRoot;
        public Vector2 Position;
        public float Phase;
    }

    private sealed class Effects
    {
        public float GumRemaining;
        public float DrinkRemaining;
        public float WaterRemaining;
    }

    private readonly List<Pickup> pickups = new List<Pickup>();
    private readonly Dictionary<string, Sprite[]> actionFrames = new Dictionary<string, Sprite[]>();
    private Sprite spawnPadSprite;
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

        UpdatePickupMotion();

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
            if (pickup.PadRoot) Destroy(pickup.PadRoot);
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

        Sprite[] frames = new Sprite[6];
        if (type == MatchItemType.WaterGun)
        {
            // Water-gun poses overlap the equal-width grid, so crop each silhouette at its actual bounds.
            int[] starts = playerId == 1
                ? new[] { 0, 344, 704, 1045, 1490, 1815 }
                : new[] { 0, 361, 704, 1045, 1490, 1815 };
            int[] ends = { 344, 689, 1010, 1487, 1815, 2172 };
            int[] anchors = playerId == 1
                ? new[] { 180, 508, 840, 1190, 1647, 1993 }
                : new[] { 170, 505, 840, 1190, 1650, 2000 };

            for (int i = 0; i < frames.Length; i++)
            {
                int start = Mathf.RoundToInt(starts[i] * strip.width / 2172f);
                int end = Mathf.RoundToInt(ends[i] * strip.width / 2172f);
                float pivotX = Mathf.Clamp01((anchors[i] * strip.width / 2172f - start) / (end - start));
                frames[i] = Sprite.Create(
                    strip,
                    new Rect(start, 0, end - start, strip.height),
                    new Vector2(pivotX, 0.5f),
                    365f,
                    0,
                    SpriteMeshType.FullRect);
                frames[i].name = System.IO.Path.GetFileName(path) + "_" + i;
            }
        }
        else
        {
            int frameWidth = strip.width / frames.Length;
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
        pickupY = SpawnPadWorldY + PickupFloatHeight;
        float inset = Mathf.Min(1.15f, (rightBoundary.position.x - leftBoundary.position.x) * 0.2f);

        MatchItemType leftType = MakeRandomType();
        MatchItemType rightType = MakeRandomType();
        CreatePickup(leftType, leftBoundary.position.x + inset, SpawnPadWorldY, "Left");
        CreatePickup(rightType, rightBoundary.position.x - inset, SpawnPadWorldY, "Right");
        Debug.Log($"Spawned item pair: left={leftType}, right={rightType}.");
    }

    private static MatchItemType MakeRandomType() => (MatchItemType)UnityEngine.Random.Range(0, 3);

    private void CreatePickup(MatchItemType type, float x, float padY, string side)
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

        if (!spawnPadSprite)
            spawnPadSprite = Resources.Load<Sprite>("Items/SpawnPad");

        GameObject padRoot = null;
        if (spawnPadSprite)
        {
            padRoot = new GameObject("ItemSpawnPad_" + side);
            padRoot.transform.position = new Vector3(x, padY, 0f);
            padRoot.transform.localScale = Vector3.one * 0.12f;
            SpriteRenderer padRenderer = padRoot.AddComponent<SpriteRenderer>();
            padRenderer.sprite = spawnPadSprite;
            padRenderer.sortingLayerID = arena ? arena.sortingLayerID : 0;
            padRenderer.sortingOrder = arena ? arena.sortingOrder + 1 : 0;
        }
        else
        {
            Debug.LogError("Missing item spawn pad: Assets/Resources/Items/SpawnPad.png");
        }

        GameObject root = new GameObject("ItemPickup_" + side + "_" + type);
        root.transform.position = new Vector3(x, pickupY, 0f);
        root.transform.localScale = Vector3.one * 0.0875f;
        SpriteRenderer renderer = root.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingLayerID = arena ? arena.sortingLayerID : 0;
        renderer.sortingOrder = arena ? arena.sortingOrder + 2 : 0;
        pickups.Add(new Pickup
        {
            Type = type,
            Root = root,
            PadRoot = padRoot,
            Position = root.transform.position,
            Phase = UnityEngine.Random.Range(0f, Mathf.PI * 2f)
        });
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

    private void UpdatePickupMotion()
    {
        float time = Time.unscaledTime;
        foreach (Pickup pickup in pickups)
        {
            if (!pickup.Root) continue;
            float y = pickupY + Mathf.Sin(time * 2.5f + pickup.Phase) * 0.12f;
            pickup.Root.transform.position = new Vector3(pickup.Position.x, y, 0f);
            pickup.Position = pickup.Root.transform.position;
        }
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
        {
            if (pickup.Root) Destroy(pickup.Root);
            if (pickup.PadRoot) Destroy(pickup.PadRoot);
        }
        pickups.Clear();
    }

    private void OnDestroy()
    {
        foreach (Sprite[] frames in actionFrames.Values)
            foreach (Sprite frame in frames)
                if (frame) Destroy(frame);
    }
}
