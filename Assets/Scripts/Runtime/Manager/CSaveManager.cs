using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

[Serializable, JsonObject(ItemRequired = Required.Always)]
public class CSaveData
{
    public int version;
    public int completedDays;
    public int balance;
    public Dictionary<ECafeUpgrade, int> upgrades;
    public bool waterPlaced;
    public bool milkPlaced;
    public int acknowledgedUnlockDay;
    public List<MachineSaveData> machines;
    [JsonProperty(Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
    public List<MachineSaveData> storedMachines;
    public List<CustomerSaveData> customers;
    [JsonProperty(Required = Required.Default)]
    public List<CFurnitureSaveData> furniture = new List<CFurnitureSaveData>();
    [JsonProperty(Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
    public CAchievementSaveData achievements;
    [JsonProperty(Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
    public string cafeOpenTrackId;
    [JsonProperty(Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
    public string cafeClosedTrackId;
    [JsonProperty(Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
    public List<string> purchasedCafeTrackIds;
    // [추가] 묘기카페 영구 진행 기록입니다. 기존 저장 파일에 이 항목이 없어도 정상적으로 로드합니다.
    [JsonProperty(Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
    public TrickCafeProgressData trickCafeProgress;
}

[Serializable, JsonObject(ItemRequired = Required.Always)]
public class MachineSaveData
{
    public string slotId;
    public int machineId;
    public bool upgraded;
    public bool enhancedOutput;
    [JsonProperty(Required = Required.Default, DefaultValueHandling = DefaultValueHandling.Ignore)]
    public int outputVariant;
}

[Serializable, JsonObject(ItemRequired = Required.Always)]
public class CustomerSaveData
{
    public int customerId;
    public int affinity;
    public bool firstDialogueSeen;
    [JsonProperty(Required = Required.Default, DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool affinityHalf;
    [JsonProperty(Required = Required.Default, DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool isRegular;
    [JsonProperty(Required = Required.Default, DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool regularFirstDialogueSeen;
    [JsonProperty(Required = Required.Default, DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool firstPerformanceDialogueSeen;

    [JsonProperty(Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
    public Dictionary<int, int> servedDrinkCounts;

    internal CustomerSaveData CopyFor(int id)
    {
        var copy = (CustomerSaveData)MemberwiseClone();
        copy.customerId = id;
        if (servedDrinkCounts != null) copy.servedDrinkCounts = new Dictionary<int, int>(servedDrinkCounts);
        return copy;
    }
}

public static class CSaveManager
{
    public const int Version = 5;
    private const int LegacyBlackTeaMachineId = 3;
    private const int MatchaMachineId = 2;
    private const int LegacySodaMachineId = 6;
    private const int WaterDispenserId = 5;
    private const int FruitJuicerMachineId = 11;
    public const int SlotCount = 3;
    private const string LastSlotKey = "SudalCafe.LastStartedSaveSlot";

    public static bool IsValidSlot(int slot) => slot >= 1 && slot <= SlotCount;

    public static int LastStartedSlot
    {
        get
        {
            int slot = PlayerPrefs.GetInt(LastSlotKey, 1);
            return IsValidSlot(slot) ? slot : 1;
        }
    }

    public static void RememberStartedSlot(int slot)
    {
        if (!IsValidSlot(slot)) return;
        try
        {
            PlayerPrefs.SetInt(LastSlotKey, slot);
            PlayerPrefs.Save();
        }
        catch (PlayerPrefsException e)
        {
            Debug.LogWarning($"마지막 세이브 슬롯을 기록하지 못했습니다. {e.Message}");
        }
    }

    public static string GetSavePath(int slot)
    {
        if (!IsValidSlot(slot)) throw new ArgumentOutOfRangeException(nameof(slot));
        string filename = slot == 1 ? "SudalCafe.json" : $"SudalCafe-{slot}.json";
        return Path.Combine(Application.persistentDataPath, filename);
    }

    // 파일이 없는 첫 실행만 data가 null인 상태로 성공한다.
    public static bool TryLoad(string path, out CSaveData data, bool logFailure = true)
    {
        data = null;
        try
        {
            string json = File.ReadAllText(path);
            CSaveData loaded = JsonConvert.DeserializeObject<CSaveData>(json);
            if (loaded?.version == 1) UpgradeV1ToV2(loaded);
            if (loaded?.version == 2)
            {
                loaded.furniture = new List<CFurnitureSaveData>();
                loaded.version = 3;
            }
            if (loaded?.version == 3) UpgradeV3ToV4(loaded);
            if (loaded?.version == 4) UpgradeV4ToV5(loaded);
            if (loaded == null || loaded.version != Version)
                throw new InvalidDataException($"지원하지 않는 저장 버전입니다. {loaded?.version}");
            if (loaded.storedMachines == null)
                throw new InvalidDataException("기계 보관함 정보가 누락되었습니다.");

            data = loaded;
            return true;
        }
        catch (FileNotFoundException)
        {
            return true;
        }
        catch (DirectoryNotFoundException)
        {
            return true;
        }
        catch (Exception e)
        {
            if (logFailure) Debug.LogWarning($"수달카페 저장 파일을 읽지 못했습니다. {e.Message}");
            return false;
        }
    }

    private static void UpgradeV1ToV2(CSaveData data)
    {
        // v1의 설치 기계는 그대로 보유한 것으로 계산하고, 없던 보관함은 빈 상태로 시작한다.
        if (data.storedMachines == null) data.storedMachines = new List<MachineSaveData>();
        if (data.machines != null)
            foreach (MachineSaveData machine in data.machines) ConvertLegacySoda(machine);
        foreach (MachineSaveData machine in data.storedMachines) ConvertLegacySoda(machine);
        data.version = 2;
    }

    private static void UpgradeV3ToV4(CSaveData data)
    {
        if (data.machines != null)
            foreach (MachineSaveData machine in data.machines) ConvertLegacyBlackTea(machine);
        if (data.storedMachines != null)
            foreach (MachineSaveData machine in data.storedMachines) ConvertLegacyBlackTea(machine);
        data.version = 4;
    }

    private static void UpgradeV4ToV5(CSaveData data)
    {
        if (data.machines != null)
            foreach (MachineSaveData machine in data.machines) ConvertLegacyFruitMode(machine);
        if (data.storedMachines != null)
            foreach (MachineSaveData machine in data.storedMachines) ConvertLegacyFruitMode(machine);
        data.version = 5;
    }

    private static void ConvertLegacyFruitMode(MachineSaveData machine)
    {
        if (machine == null || machine.machineId != FruitJuicerMachineId) return;

        // V4: lemon / peach / strawberry. V5: lemon / strawberry / banana.
        if (machine.outputVariant == 1) machine.outputVariant = 2;
        else if (machine.outputVariant == 2) machine.outputVariant = 1;
    }

    private static void ConvertLegacyBlackTea(MachineSaveData machine)
    {
        if (machine == null || machine.machineId != LegacyBlackTeaMachineId) return;

        machine.machineId = MatchaMachineId;
        machine.upgraded = true;
        machine.enhancedOutput = true;
    }

    private static void ConvertLegacySoda(MachineSaveData machine)
    {
        if (machine == null || machine.machineId != LegacySodaMachineId) return;

        machine.machineId = WaterDispenserId;
        machine.upgraded = true;
        machine.enhancedOutput = true;
    }

    public static bool HasSave(int slot) => IsValidSlot(slot) && File.Exists(GetSavePath(slot));

    public static bool TryDeleteSlot(int slot)
    {
        return IsValidSlot(slot) && TryDeleteSaveFiles(GetSavePath(slot));
    }

    private static bool TryDeleteSaveFiles(string path)
    {
        try
        {
            // Delete the temporary write first so a failure does not hide the original save.
            File.Delete(path + ".tmp");
            File.Delete(path);
            return true;
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            Debug.LogWarning($"Could not delete the save slot: {e.Message}");
            return false;
        }
    }

    public static bool TrySave(string path, CSaveData data, bool replaceExisting = true)
    {
        string temp = path + ".tmp";
        try
        {
            if (data == null || data.version != Version || data.storedMachines == null || !CCafeFurnitureRules.Validate(data.furniture))
                throw new InvalidDataException("현재 버전과 기계 보관함 정보가 있어야 저장할 수 있습니다.");

            string json = JsonConvert.SerializeObject(data, Formatting.Indented);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(temp, json);
            if (replaceExisting && File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
            return true;
        }
        catch (Exception e)
        {
            Debug.LogWarning($"수달카페 저장 실패. {e.Message}");
            return false;
        }
    }
}
