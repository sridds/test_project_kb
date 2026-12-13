using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

public class SaveManager
{
    public static string SaveFilePath() => Path.Combine(Application.persistentDataPath, "save.save");
    public static bool DoesSaveFileExist() => File.Exists(SaveFilePath());

    public static void DeleteData()
    {
        if (!DoesSaveFileExist()) return;

        Debug.Log("Deleting save data");
        File.Delete(SaveFilePath());
    }

    public static bool Save(SaveData data)
    {
        string path = SaveFilePath();
        string tempPath = path + ".tmp";

        try
        {
            // Write to a temp file first, then swap it in, so a crash mid-write never destroys the old save
            Debug.Log("Writing to file");
            File.WriteAllText(tempPath, JsonConvert.SerializeObject(data));

            if (File.Exists(path))
            {
                File.Replace(tempPath, path, null);
            }
            else
            {
                File.Move(tempPath, path);
            }

            return true;
        }
        catch(Exception e)
        {
            Debug.LogError($"Unable to save data: {e.Message} {e.StackTrace}");
            return false;
        }
    }

    public static SaveData Load()
    {
        if (!File.Exists(SaveFilePath()))
        {
            Debug.Log("No save file exists!");
            throw new FileNotFoundException($"{SaveFilePath()} does not exist!");
        }

        try
        {
            SaveData data = JsonConvert.DeserializeObject<SaveData>(File.ReadAllText(SaveFilePath()));
            return data;
        }
        catch (Exception e)
        {
            Debug.LogError($"Failed to load save data: {e.Message} {e.StackTrace}");
            throw;
        }
    }
}

[System.Serializable]
public class SaveData
{
    public float hankPositionX;
    public float hankPositionY;
    public string sceneGroupName;   // SceneLoader group the save was made in
    public int currentSceneIndex;   // kept so older save files still load
    public int roomIndex;           // kept so older save files still load; rooms are saved by roomId now
    public string roomId;           // Room.RoomId of the room the player saved in

    public PartySaveData partySaveData;
    public PartyMemberSaveData[] partyMemberSaveData;   // everyone in the party, in join order
    public string leaderKey;                            // party member who leads (PartyDataObject asset name)
    public string[] followerKeys;                       // party members following the leader, in line order
}

[System.Serializable]
public class PartySaveData
{
    public int money;
    public Consumable[] inventory;
    public Key[] keys;
}

[System.Serializable]
public class PartyMemberSaveData
{
    public string nameKey;
    public int hp;
    public Armor equippedArmor;
    public Armor[] armors;
    public Weapon equippedWeapon;
    public Weapon[] weapons;
}