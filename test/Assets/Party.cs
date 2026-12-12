using UnityEngine;
using System.Collections;
using System.Collections.Generic;

public class Party : MonoBehaviour
{
    [Header("Settings")]
    [SerializeField] private int _maxInventorySize = 12;
    [SerializeField] private int _maxKeyItemSlots = 12;
    [SerializeField] private int _maxEquippables = 48;

    [Header("References")]
    [SerializeField, Tooltip("Optional. Found automatically if left empty.")]
    private FollowerManager _followerManager;

    private int money;
    private int mana;
    private Dictionary<PartyDataObject, PartyMember> party = new Dictionary<PartyDataObject, PartyMember>();
    private Consumable[] myInventory;
    private Key[] keys;

    #region - Accessors -
    public int Money => money;
    public int Mana => mana;
    public Consumable[] Bag => myInventory;
    #endregion

    public delegate void MoneyValueChanged(int oldValue, int newValue);
    public MoneyValueChanged OnMoneyValueChanged;

    private void Awake()
    {
        foreach(FieldPartyMember member in FindObjectsByType<FieldPartyMember>(FindObjectsSortMode.None))
        {
            RegisterPartyMember(member);
        }

        foreach (PartyBattleEntity entity in FindObjectsByType<PartyBattleEntity>(FindObjectsSortMode.None))
        {
            RegisterPartyMemberFromBattle(entity);
            entity.Init(party[entity.partyData]);
        }

        // Initialize inventory
        myInventory = new Consumable[_maxInventorySize];
        keys = new Key[_maxKeyItemSlots];
    }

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

    // When registering a party member from data, this function needs to know where to spawn the party member
    public void RegisterPartyMember(PartyDataObject data, Vector2 spawnPoint)
    {
        CreatePartyMemberFromData(data);

        // Create party member on field
        FieldPartyMember fieldMember = Instantiate(data.DefaultPrefab, transform);
        fieldMember.transform.position = spawnPoint;
    }

    // Adds member to the party
    public void RegisterPartyMember(FieldPartyMember fieldMember)
    {
        CreatePartyMemberFromData(fieldMember.myDataObject);
    }

    // Adds member to the party. TEMP.
    public void RegisterPartyMemberFromBattle(PartyBattleEntity battleEntity)
    {
        CreatePartyMemberFromData(battleEntity.partyData);
    }

    /// <summary>
    /// Adds an overworld character to the party and walks them to their place at the end of the follow line.
    /// Yields until they (and anyone else who had to shuffle into place) have arrived. The caller decides
    /// whether the player is frozen meanwhile.
    /// </summary>
    public IEnumerator JoinPartyRoutine(FieldPartyMember member)
    {
        if (member == null) yield break;

        if (!member.TryGetComponent(out Follower follower))
        {
            Debug.LogError($"[{nameof(Party)}] {member.name} has no Follower component, so it can't join the follow line.");
            yield break;
        }

        if (_followerManager == null) _followerManager = FindFirstObjectByType<FollowerManager>();
        if (_followerManager == null)
        {
            Debug.LogError($"[{nameof(Party)}] No FollowerManager in the loaded scenes, so {member.name} can't join the follow line.");
            yield break;
        }

        RegisterPartyMember(member);
        yield return _followerManager.JoinRoutine(follower);
    }

    public bool IsInParty(PartyDataObject data) => data != null && party.ContainsKey(data);

    // Create / load party member data and add to the list of party members. This function will handle loading data from file aswell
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

        Debug.Log($"Registered new party member: [{data.DefaultStats.Name}]");
    }

    public PartyMember GetPartyMember(PartyDataObject obj) => party[obj];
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
