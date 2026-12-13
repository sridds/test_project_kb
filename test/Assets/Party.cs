using UnityEngine;
using System.Collections;
using System.Collections.Generic;

/// <summary>
/// Who is in the party, plus the shared money and bag.
///
/// Global: created once by the Bootstrapper and lives in the Bootstrap scene, so it outlives scene loads.
/// The members' overworld objects (FieldPartyMember) are spawned into the gameplay scene and unload with it.
///
/// Being in the party and following the leader are separate: the FollowerManager decides who follows, and a
/// party member doesn't have to be following (nor does a follower have to be in the party).
///
/// Flow (driven by the GameManager while the screen is black):
///  - New game: StartNewGame spawns the starting leader (Hank) and makes them the leader
///  - Continue: LoadFromSave rebuilds the members, spawns the leader and whoever was following
///  - Save point: WriteToSave records the members, the leader and the follow order
///  - Back to the menu: ResetParty forgets everything
/// </summary>
public class Party : MonoBehaviour
{
    public static Party Instance { get; private set; }

    [Header("Members")]
    [SerializeField, Tooltip("Spawned and made the leader when a new game starts (and when a save doesn't say who leads)")]
    private PartyDataObject _startingLeader;

    [SerializeField, Tooltip("Every character that can be in the party. Saves refer to members by their asset name, so a character must be listed here (or be the starting leader) to be loaded back.")]
    private PartyDataObject[] _knownMembers;

    [Header("Settings")]
    [SerializeField] private int _maxInventorySize = 12;
    [SerializeField] private int _maxKeyItemSlots = 12;
    [SerializeField] private int _maxEquippables = 48;

    private int money;
    private int mana;
    private readonly Dictionary<PartyDataObject, PartyMember> party = new Dictionary<PartyDataObject, PartyMember>();
    private readonly List<PartyDataObject> memberOrder = new List<PartyDataObject>();
    private readonly Dictionary<PartyDataObject, FieldPartyMember> fieldMembers = new Dictionary<PartyDataObject, FieldPartyMember>();
    private PartyDataObject leaderData;
    private Consumable[] myInventory;
    private Key[] keys;

    #region - Accessors -
    public int Money => money;
    public int Mana => mana;
    public Consumable[] Bag => myInventory;

    /// <summary>
    /// Party members in the order they joined
    /// </summary>
    public IReadOnlyList<PartyDataObject> Members => memberOrder;
    public PartyDataObject LeaderData => leaderData;
    public FieldPartyMember LeaderObject => GetFieldMember(leaderData);
    #endregion

    public delegate void MoneyValueChanged(int oldValue, int newValue);
    public MoneyValueChanged OnMoneyValueChanged;

    // Statics survive play sessions when domain reload is turned off, so reset them on every Play
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Instance = null;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning($"[{nameof(Party)}] A second Party was found on \"{name}\" in \"{gameObject.scene.name}\". Removing it. The Party is created by the Bootstrapper; remove this one from the scene.");
            Destroy(this);
            return;
        }

        Instance = this;

        myInventory = new Consumable[_maxInventorySize];
        keys = new Key[_maxKeyItemSlots];

        // Test battle scenes played on their own carry their party in the scene. TEMP.
        foreach (PartyBattleEntity entity in FindObjectsByType<PartyBattleEntity>(FindObjectsSortMode.None))
        {
            RegisterPartyMemberFromBattle(entity);
            entity.Init(party[entity.partyData]);
        }
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    #region - Money -

    public void AddMoney(int amount)
    {
        money += amount;
        OnMoneyValueChanged?.Invoke(money - amount, money);
    }

    public void TakeMoney(int amount)
    {
        money -= amount;
        OnMoneyValueChanged?.Invoke(money + amount, money);
    }

    #endregion

    #region - Game Flow -

    /// <summary>
    /// Forgets every member, the money and the bag. Field objects aren't destroyed: they unload with the gameplay scene.
    /// </summary>
    public void ResetParty()
    {
        party.Clear();
        memberOrder.Clear();
        fieldMembers.Clear();
        leaderData = null;

        money = 0;
        mana = 0;
        myInventory = new Consumable[_maxInventorySize];
        keys = new Key[_maxKeyItemSlots];
    }

    /// <summary>
    /// Fresh party: just the starting leader, spawned at the given position and made the leader.
    /// Call while the gameplay scene is loaded and active.
    /// </summary>
    public void StartNewGame(Vector2 spawnPosition)
    {
        ResetParty();

        if (_startingLeader == null)
        {
            Debug.LogError($"[{nameof(Party)}] No starting leader assigned, so nobody was spawned.");
            return;
        }

        AddMember(_startingLeader);
        SpawnLeader(_startingLeader, spawnPosition);
    }

    /// <summary>
    /// Rebuilds the party from a save: members, money, the leader and whoever was following them (in order).
    /// Everyone spawns at the given position; the caller moves the leader and stacks the followers afterwards.
    /// </summary>
    public void LoadFromSave(SaveData save, Vector2 spawnPosition)
    {
        ResetParty();

        if (save == null)
        {
            StartNewGame(spawnPosition);
            return;
        }

        if (save.partySaveData != null) money = save.partySaveData.money;

        if (save.partyMemberSaveData != null)
        {
            foreach (PartyMemberSaveData memberSave in save.partyMemberSaveData)
            {
                if (memberSave == null) continue;

                PartyDataObject data = FindMemberData(memberSave.nameKey);
                if (data == null)
                {
                    Debug.LogWarning($"[{nameof(Party)}] The save has party member \"{memberSave.nameKey}\", who isn't in the Party's Known Members. Skipping them.");
                    continue;
                }

                AddMember(data);
            }
        }

        // Older saves don't say who leads
        PartyDataObject leader = FindMemberData(save.leaderKey);
        if (leader == null) leader = _startingLeader;

        if (leader == null)
        {
            Debug.LogError($"[{nameof(Party)}] The save has no leader and no starting leader is assigned, so nobody was spawned.");
            return;
        }

        AddMember(leader);
        SpawnLeader(leader, spawnPosition);

        if (save.followerKeys == null) return;

        foreach (string key in save.followerKeys)
        {
            PartyDataObject data = FindMemberData(key);
            if (data == null || data == leader || !IsInParty(data)) continue;

            SpawnFollower(data, spawnPosition);
        }
    }

    /// <summary>
    /// Records the members, money, leader and follow order into the save data
    /// </summary>
    public void WriteToSave(SaveData save)
    {
        if (save == null) return;

        if (save.partySaveData == null) save.partySaveData = new PartySaveData();
        save.partySaveData.money = money;

        save.leaderKey = KeyOf(leaderData);

        save.partyMemberSaveData = new PartyMemberSaveData[memberOrder.Count];
        for (int i = 0; i < memberOrder.Count; i++)
        {
            save.partyMemberSaveData[i] = new PartyMemberSaveData { nameKey = KeyOf(memberOrder[i]) };
        }

        // Only party members are saved as followers. Anyone else following (an escorted NPC, say) belongs to
        // the room they came from and is set up again by that room.
        var followerKeys = new List<string>();
        if (FollowerManager.Instance != null)
        {
            foreach (Follower follower in FollowerManager.Instance.Followers)
            {
                if (follower == null || !follower.TryGetComponent(out FieldPartyMember member)) continue;
                if (!IsInParty(member.myDataObject)) continue;

                followerKeys.Add(KeyOf(member.myDataObject));
            }
        }

        save.followerKeys = followerKeys.ToArray();
    }

    #endregion

    #region - Members -

    /// <summary>
    /// Adds a character to the party (data only: nothing is spawned and they don't start following)
    /// </summary>
    public void AddMember(PartyDataObject data)
    {
        CreatePartyMemberFromData(data);
    }

    /// <summary>
    /// Takes a character out of the party. Their field object and whether they follow are left alone.
    /// </summary>
    public void RemoveMember(PartyDataObject data)
    {
        if (data == null || !party.Remove(data)) return;

        memberOrder.Remove(data);
        fieldMembers.Remove(data);
        if (leaderData == data) leaderData = null;
    }

    // Adds the character to the party and spawns their field object at the spawn point (not following)
    public void RegisterPartyMember(PartyDataObject data, Vector2 spawnPoint)
    {
        CreatePartyMemberFromData(data);
        SpawnFieldMember(data, spawnPoint);
    }

    // Adds an existing field object's character to the party
    public void RegisterPartyMember(FieldPartyMember fieldMember)
    {
        if (fieldMember == null) return;

        CreatePartyMemberFromData(fieldMember.myDataObject);
        if (fieldMember.myDataObject != null) fieldMembers[fieldMember.myDataObject] = fieldMember;
    }

    // Adds member to the party. TEMP.
    public void RegisterPartyMemberFromBattle(PartyBattleEntity battleEntity)
    {
        CreatePartyMemberFromData(battleEntity.partyData);
    }

    /// <summary>
    /// Adds an overworld character to the party and, if they can follow, walks them to their place at the end of
    /// the follow line. Yields until they (and anyone else who had to shuffle into place) have arrived. The caller
    /// decides whether the player is frozen meanwhile.
    /// </summary>
    public IEnumerator JoinPartyRoutine(FieldPartyMember member)
    {
        if (member == null) yield break;

        RegisterPartyMember(member);

        if (!member.TryGetComponent(out Follower follower))
        {
            Debug.LogWarning($"[{nameof(Party)}] {member.name} joined the party but has no Follower component, so they won't follow the leader.");
            yield break;
        }

        yield return follower.StartFollowingRoutine();
    }

    public bool IsInParty(PartyDataObject data) => data != null && party.ContainsKey(data);

    public PartyMember GetPartyMember(PartyDataObject obj) => party[obj];

    /// <summary>
    /// The character's overworld object, or null if they don't have one right now
    /// </summary>
    public FieldPartyMember GetFieldMember(PartyDataObject data)
    {
        if (data == null || !fieldMembers.TryGetValue(data, out FieldPartyMember member)) return null;
        return member;   // may be a destroyed object; Unity's == null catches that for callers
    }

    // Create / load party member data and add to the list of party members
    private void CreatePartyMemberFromData(PartyDataObject data)
    {
        if (data == null)
        {
            Debug.LogError($"[{nameof(Party)}] Tried to register a party member with no PartyDataObject.");
            return;
        }

        // The same character can show up twice (e.g. a field member and a battle entity); keep the first one
        if (party.ContainsKey(data)) return;

        PartyMember partyMember = new PartyMember(data, _maxEquippables);
        party.Add(data, partyMember);
        memberOrder.Add(data);

        Debug.Log($"Registered new party member: [{data.DefaultStats.Name}]");
    }

    #endregion

    #region - Spawning -

    // Field objects are spawned into the active (gameplay) scene so they unload with it
    private FieldPartyMember SpawnFieldMember(PartyDataObject data, Vector2 position)
    {
        FieldPartyMember existing = GetFieldMember(data);
        if (existing != null) return existing;

        if (data.DefaultPrefab == null)
        {
            Debug.LogError($"[{nameof(Party)}] {data.name} has no Default Prefab, so they can't be spawned.");
            return null;
        }

        Vector3 spawn = new Vector3(position.x, position.y, data.DefaultPrefab.transform.position.z);
        FieldPartyMember member = Instantiate(data.DefaultPrefab, spawn, Quaternion.identity);
        member.name = data.DefaultPrefab.name;
        fieldMembers[data] = member;

        if (member.gameObject.scene == gameObject.scene)
        {
            Debug.LogWarning($"[{nameof(Party)}] {member.name} was spawned into the Bootstrap scene, so it won't unload with the gameplay scenes. Give the gameplay scene group an ActiveScene entry.");
        }

        return member;
    }

    private void SpawnLeader(PartyDataObject data, Vector2 position)
    {
        FieldPartyMember member = SpawnFieldMember(data, position);
        if (member == null) return;

        if (!member.TryGetComponent(out UnitMovement movement))
        {
            Debug.LogError($"[{nameof(Party)}] {member.name} has no UnitMovement, so they can't lead.");
            return;
        }

        leaderData = data;

        if (FollowerManager.Instance == null)
        {
            Debug.LogError($"[{nameof(Party)}] No FollowerManager exists, so nobody will follow {member.name}. Add the FollowerManager prefab to the Bootstrapper's dependencies.");
            return;
        }

        FollowerManager.Instance.SetLeader(movement);
    }

    private void SpawnFollower(PartyDataObject data, Vector2 position)
    {
        FieldPartyMember member = SpawnFieldMember(data, position);
        if (member == null) return;

        if (!member.TryGetComponent(out Follower follower))
        {
            Debug.LogWarning($"[{nameof(Party)}] {member.name} was following when the game was saved but has no Follower component.");
            return;
        }

        follower.StartFollowing();
    }

    #endregion

    #region - Save keys -

    private static string KeyOf(PartyDataObject data) => data != null ? data.name : string.Empty;

    private PartyDataObject FindMemberData(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;

        if (_startingLeader != null && _startingLeader.name == key) return _startingLeader;

        if (_knownMembers != null)
        {
            foreach (PartyDataObject data in _knownMembers)
            {
                if (data != null && data.name == key) return data;
            }
        }

        foreach (PartyDataObject data in memberOrder)
        {
            if (data != null && data.name == key) return data;
        }

        return null;
    }

    #endregion
}

public class PartyMember : Unit
{
    private PartyDataObject partyData;

    // Party members carry their own exclusive weapons and armors (like Deltarune) max of 48
    private Weapon[] weapons;
    private Armor[] armors;

    // Equipped items
    private Weapon equippedWeapon;
    private Armor equippedArmor;

    #region Accessors
    public PartyDataObject PartyData { get { return partyData; } }
    public Weapon EquippedWeapon { get { return equippedWeapon; } }
    public Armor EquippedArmor { get { return equippedArmor; } }
    #endregion

    public PartyMember(PartyDataObject data, int maxInventorySize) : base(data) 
    {
        health = new Health();
        weapons = new Weapon[maxInventorySize];
        armors = new Armor[maxInventorySize];
    }

    public void EquipWeapon(int slotIndex)
    {
        if (slotIndex > weapons.Length || slotIndex < 0) return;

        // Swap current equipped weapon with weapon at slotIndex
        Weapon temp = weapons[slotIndex];
        weapons[slotIndex] = equippedWeapon;
        equippedWeapon = temp;
    }

    public void EquipArmor(int slotIndex)
    {
        if (slotIndex > weapons.Length || slotIndex < 0) return;

        // Swap current equipped armor with armor at slotIndex
        Armor temp = armors[slotIndex];
        armors[slotIndex] = equippedArmor;
        equippedArmor = temp;
    }
}
