using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

[Serializable]
public class GameRecordsData
{
    public float fastestChaserTime;
    public int longestEvaderStreak;
}

[Serializable]
public class GameRecordsSaveData
{
    public GameRecordsData records;
    public string signature;
}

public static class GameRecordsManager
{
    // This key detects ordinary local JSON edits. Because it is embedded in an
    // offline client, it is not a guarantee against a determined attacker.
    private const string IntegrityKey =
        "GCT_RECORDS_INTEGRITY_V1_7F3A91C2B8D64E05A1C9F4276B30D8E2";

    private static GameRecordsData records;
    private static int currentEvaderStreak;
    private static bool isLoaded;

    private static string SavePath =>
        Path.Combine(
            Application.persistentDataPath,
            "game_records.json"
        );

    public static string GetSavePath()
    {
        return SavePath;
    }

    public static float FastestChaserTime
    {
        get
        {
            LoadRecords();
            return records.fastestChaserTime;
        }
    }

    public static int LongestEvaderStreak
    {
        get
        {
            LoadRecords();
            return records.longestEvaderStreak;
        }
    }

    public static int CurrentEvaderStreak =>
        currentEvaderStreak;

    public static void StartNewSession()
    {
        LoadRecords();

        currentEvaderStreak = 0;
    }

    public static void RegisterRoundResult(
        CharacterRoleType playerRole,
        CharacterRoleType winningRole,
        float elapsedTime)
    {
        LoadRecords();

        // Player is Chaser.
        // Only a successful Player Chaser victory
        // can update the fastest record.
        if (playerRole == CharacterRoleType.Chaser)
        {
            if (winningRole != CharacterRoleType.Chaser)
                return;

            if (elapsedTime <= 0f ||
                float.IsNaN(elapsedTime) ||
                float.IsInfinity(elapsedTime))
                return;

            if (records.fastestChaserTime <= 0f ||
                elapsedTime < records.fastestChaserTime)
            {
                records.fastestChaserTime = elapsedTime;
                SaveRecords();
            }

            // Do not modify the Evader streak.
            return;
        }

        // Player is Evader.
        if (playerRole == CharacterRoleType.Evader)
        {
            if (winningRole == CharacterRoleType.Evader)
            {
                currentEvaderStreak++;

                if (currentEvaderStreak >
                    records.longestEvaderStreak)
                {
                    records.longestEvaderStreak =
                        currentEvaderStreak;

                    SaveRecords();
                }
            }
            else
            {
                // Only an Evader loss resets the streak.
                currentEvaderStreak = 0;
            }
        }
    }

    private static void LoadRecords()
    {
        if (isLoaded)
            return;

        records = new GameRecordsData();

        if (!File.Exists(SavePath))
        {
            isLoaded = true;
            return;
        }

        try
        {
            string json = File.ReadAllText(SavePath);

            GameRecordsSaveData saveData =
                JsonUtility.FromJson<GameRecordsSaveData>(json);

            // New signed format.
            if (saveData != null && saveData.records != null)
            {
                if (string.IsNullOrEmpty(saveData.signature))
                {
                    // Unsigned wrapper: migrate its records once.
                    records = saveData.records;
                    SanitizeRecords();
                    SaveRecords();

                    Debug.Log(
                        "GAME RECORDS | Legacy records migrated to signed format."
                    );
                }
                else if (VerifySignature(
                    saveData.records,
                    saveData.signature))
                {
                    records = saveData.records;

                    if (!AreRecordsValid(records))
                    {
                        RejectInvalidRecords(
                            "The signed record data contains invalid values."
                        );
                    }
                }
                else
                {
                    RejectInvalidRecords(
                        "Record integrity verification failed. The save may have been modified."
                    );
                }
            }
            else
            {
                // Original legacy format stored the record fields at the root.
                GameRecordsData legacyRecords =
                    JsonUtility.FromJson<GameRecordsData>(json);

                if (legacyRecords == null)
                {
                    RejectInvalidRecords(
                        "The record file could not be parsed."
                    );
                }
                else
                {
                    records = legacyRecords;
                    SanitizeRecords();
                    SaveRecords();

                    Debug.Log(
                        "GAME RECORDS | Existing unsigned records migrated to signed format."
                    );
                }
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning(
                $"GAME RECORDS | Failed to load or verify records: {exception.Message}"
            );

            records = new GameRecordsData();
            SaveRecords();
        }

        if (records == null)
            records = new GameRecordsData();

        isLoaded = true;
    }

    private static void SaveRecords()
    {
        try
        {
            if (records == null)
                records = new GameRecordsData();

            string signature = GenerateSignature(records);

            GameRecordsSaveData saveData =
                new GameRecordsSaveData
                {
                    records = records,
                    signature = signature
                };

            string json =
                JsonUtility.ToJson(saveData, true);

            File.WriteAllText(SavePath, json);
        }
        catch (Exception exception)
        {
            Debug.LogError(
                $"GAME RECORDS | Failed to save records: {exception.Message}"
            );
        }
    }

    private static string GenerateSignature(GameRecordsData data)
    {
        string payload = JsonUtility.ToJson(data);
        byte[] keyBytes = Encoding.UTF8.GetBytes(IntegrityKey);
        byte[] payloadBytes = Encoding.UTF8.GetBytes(payload);

        using (HMACSHA256 hmac = new HMACSHA256(keyBytes))
        {
            byte[] hash = hmac.ComputeHash(payloadBytes);
            return BitConverter.ToString(hash).Replace("-", "");
        }
    }

    private static bool VerifySignature(
        GameRecordsData data,
        string savedSignature)
    {
        if (data == null || string.IsNullOrEmpty(savedSignature))
            return false;

        string expectedSignature = GenerateSignature(data);

        return ConstantTimeEquals(
            expectedSignature,
            savedSignature
        );
    }

    // Avoid an early-exit string comparison when checking signatures.
    private static bool ConstantTimeEquals(string first, string second)
    {
        if (first == null || second == null)
            return false;

        int difference = first.Length ^ second.Length;
        int length = Math.Min(first.Length, second.Length);

        for (int i = 0; i < length; i++)
            difference |= first[i] ^ second[i];

        return difference == 0;
    }

    private static bool AreRecordsValid(GameRecordsData data)
    {
        return data != null &&
               data.fastestChaserTime >= 0f &&
               !float.IsNaN(data.fastestChaserTime) &&
               !float.IsInfinity(data.fastestChaserTime) &&
               data.longestEvaderStreak >= 0;
    }

    private static void SanitizeRecords()
    {
        if (records == null)
            records = new GameRecordsData();

        if (records.fastestChaserTime < 0f ||
            float.IsNaN(records.fastestChaserTime) ||
            float.IsInfinity(records.fastestChaserTime))
        {
            records.fastestChaserTime = 0f;
        }

        if (records.longestEvaderStreak < 0)
            records.longestEvaderStreak = 0;
    }

    private static void RejectInvalidRecords(string reason)
    {
        Debug.LogWarning(
            $"GAME RECORDS | {reason} Saved records have been reset to safe defaults."
        );

        records = new GameRecordsData();
        SaveRecords();
    }
}
