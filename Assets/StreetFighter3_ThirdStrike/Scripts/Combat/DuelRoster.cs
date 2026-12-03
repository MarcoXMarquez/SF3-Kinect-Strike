using System;
using UnityEngine;

public class DuelRoster : ScriptableObject
{
    [Serializable]
    public class Motion
    {
        public string name;
        public Sprite[] frames;
        public int loopStartFrame;
    }

    [Serializable]
    public class FighterProfile
    {
        public string id;
        public string displayName;
        public string voicePrefix;
        public Motion[] motions;
    }

    public Motion[] ken;
    public Motion[] ryu;
    public FighterProfile[] extraFighters;

    public Motion[] GetMotions(string fighterId, out string displayName, out string voicePrefix)
    {
        if (!string.IsNullOrEmpty(fighterId) && extraFighters != null)
        {
            for (int i = 0; i < extraFighters.Length; i++)
            {
                FighterProfile p = extraFighters[i];
                if (p != null && p.motions != null && p.motions.Length > 0 &&
                    string.Equals(p.id, fighterId, StringComparison.OrdinalIgnoreCase))
                {
                    displayName = string.IsNullOrEmpty(p.displayName) ? p.id.ToUpper() : p.displayName;
                    voicePrefix = string.IsNullOrEmpty(p.voicePrefix) ? p.id + "_" : p.voicePrefix;
                    return p.motions;
                }
            }
        }

        if (string.Equals(fighterId, "Ryu", StringComparison.OrdinalIgnoreCase))
        {
            displayName = "RYU";
            voicePrefix = "Ryu_";
            return ryu;
        }

        displayName = "KEN";
        voicePrefix = "Ken_";
        return ken;
    }
}
