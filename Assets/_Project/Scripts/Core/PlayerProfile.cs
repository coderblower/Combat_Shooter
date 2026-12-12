using System;
using System.Collections.Generic;
using UnityEngine;

namespace CombatStrike.Core
{
    [Serializable]
    public class MissionProgress
    {
        public string id;
        public string title;
        public int current;
        public int target;
        public int cashReward;
        public bool claimed;
    }

    [Serializable]
    public class ProfileSaveData
    {
        public string playerName = "PLAYER 1818";
        public int cash = 1250;
        public int seasonLevel = 1;
        public int seasonXp = 31;
        public int dailyRewardIndex = 0;
        public string lastDailyClaimDate = "";
        public string equippedPrimary = "MCX";
        public string equippedSecondary = "HANDGUN";
        public List<string> unlockedWeapons = new List<string> { "MCX", "HANDGUN" };
        public List<MissionProgress> missions = new List<MissionProgress>();
        public float mouseSensitivity = 0.16f;
        public int botDifficulty = 1; // 0 = Easy, 1 = Normal, 2 = Hard
        public int matchMinutes = 4;
        public int scoreToWin = 3;
    }

    public static class PlayerProfile
    {
        private const string PrefKey = "CombatStrike_Profile_v1";
        private static ProfileSaveData _data;

        public static event Action OnProfileChanged;

        public static ProfileSaveData Data
        {
            get
            {
                if (_data == null) Load();
                return _data;
            }
        }

        public static void Load()
        {
            if (PlayerPrefs.HasKey(PrefKey))
            {
                try
                {
                    _data = JsonUtility.FromJson<ProfileSaveData>(PlayerPrefs.GetString(PrefKey));
                }
                catch
                {
                    _data = null;
                }
            }

            if (_data == null)
            {
                _data = new ProfileSaveData();
            }

            if (_data.unlockedWeapons == null || _data.unlockedWeapons.Count == 0)
            {
                _data.unlockedWeapons = new List<string> { "MCX", "HANDGUN" };
            }

            if (_data.missions == null || _data.missions.Count != 3)
            {
                _data.missions = new List<MissionProgress>
                {
                    new MissionProgress { id = "play_2", title = "Battle in 2 matches", current = 1, target = 2, cashReward = 300, claimed = false },
                    new MissionProgress { id = "kill_3", title = "Kill 3 enemies", current = 0, target = 3, cashReward = 300, claimed = false },
                    new MissionProgress { id = "win_1", title = "Win in 1 matches", current = 0, target = 1, cashReward = 500, claimed = false }
                };
            }
        }

        public static void Save()
        {
            if (_data == null) return;
            PlayerPrefs.SetString(PrefKey, JsonUtility.ToJson(_data));
            PlayerPrefs.Save();
            OnProfileChanged?.Invoke();
        }

        public static bool CanClaimDailyReward()
        {
            string today = DateTime.UtcNow.ToString("yyyy-MM-dd");
            return Data.lastDailyClaimDate != today && Data.dailyRewardIndex < 7;
        }

        public static string ClaimDailyReward()
        {
            if (!CanClaimDailyReward()) return "Already claimed today!";

            int day = Data.dailyRewardIndex;
            string rewardMsg;
            switch (day)
            {
                case 0:
                    Data.cash += 2500;
                    rewardMsg = "DAY 1 Claimed: +$2500 CASH!";
                    break;
                case 1:
                    rewardMsg = "DAY 2 Claimed: Ghost Tactical Avatar Unlocked!";
                    break;
                case 2:
                    Data.cash += 5000;
                    rewardMsg = "DAY 3 Claimed: +$5000 CASH!";
                    break;
                case 3:
                    Data.cash += 1500;
                    rewardMsg = "DAY 4 Claimed: Tactical Grenade Supply!";
                    break;
                case 4:
                    Data.cash += 5000;
                    rewardMsg = "DAY 5 Claimed: +$5000 CASH!";
                    break;
                case 5:
                    rewardMsg = "DAY 6 Claimed: Veteran Gold Frame Unlocked!";
                    break;
                default:
                    if (!Data.unlockedWeapons.Contains("AKM"))
                        Data.unlockedWeapons.Add("AKM");
                    rewardMsg = "DAY 7 Claimed: AKM Heavy Assault Rifle Unlocked!";
                    break;
            }

            Data.dailyRewardIndex = Mathf.Min(7, Data.dailyRewardIndex + 1);
            Data.lastDailyClaimDate = DateTime.UtcNow.ToString("yyyy-MM-dd");
            Save();
            return rewardMsg;
        }

        public static bool IsWeaponUnlocked(string id) => Data.unlockedWeapons.Contains(id);

        public static bool TryBuyOrEquipWeapon(string id, int price, bool isPrimary)
        {
            if (!IsWeaponUnlocked(id))
            {
                if (Data.cash < price) return false;
                Data.cash -= price;
                Data.unlockedWeapons.Add(id);
            }

            if (isPrimary) Data.equippedPrimary = id;
            else Data.equippedSecondary = id;

            Save();
            return true;
        }

        public static void RecordPlayerKill()
        {
            AddMissionProgress("kill_3", 1);
            AddXp(15);
            Save();
        }

        public static void RecordMatchCompleted(bool won, int captures)
        {
            AddMissionProgress("play_2", 1);
            if (won) AddMissionProgress("win_1", 1);

            Data.cash += (won ? 450 : 200) + captures * 100;
            AddXp(won ? 85 : 45);
            Save();
        }

        public static bool TryClaimMission(int index)
        {
            if (index < 0 || index >= Data.missions.Count) return false;
            var m = Data.missions[index];
            if (m.claimed || m.current < m.target) return false;
            m.claimed = true;
            Data.cash += m.cashReward;
            AddXp(50);
            Save();
            return true;
        }

        private static void AddMissionProgress(string id, int delta)
        {
            foreach (var m in Data.missions)
            {
                if (m.id == id && !m.claimed)
                {
                    m.current = Mathf.Min(m.target, m.current + delta);
                }
            }
        }

        private static void AddXp(int amount)
        {
            Data.seasonXp += amount;
            while (Data.seasonXp >= 200 && Data.seasonLevel < 28)
            {
                Data.seasonXp -= 200;
                Data.seasonLevel++;
                Data.cash += 500;
            }
        }
    }
}
