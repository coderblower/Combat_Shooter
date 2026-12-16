using System;

namespace CombatStrike.Networking
{
    [Serializable]
    public class NetBaseMsg
    {
        public string type;
        public string message;
        public string slot;
        public int team;
        public string name;
        public string peerName;
        public int peerTeam;
        public string hostName;
        public string clientName;
        public int matchMinutes;
        public int scoreToWin;
        public string[] lanIps;
        public bool hasHost;
        public int playerCount;
    }

    [Serializable]
    public class NetHostCreateMsg
    {
        public string type = "host_create";
        public string name;
        public int matchMinutes;
        public int scoreToWin;
    }

    [Serializable]
    public class NetJoinRoomMsg
    {
        public string type = "join_room";
        public string name;
    }

    [Serializable]
    public class NetPlayerStateMsg
    {
        public string type = "state";
        public float x, y, z;
        public float yaw;
        public float pitch;
        public float spd;
        public bool crouch;
        public bool dead;
        public string wpn;
        public int hp;
        public int arm;
    }

    [Serializable]
    public class NetFireMsg
    {
        public string type = "fire";
        public float mx, my, mz;
        public float ex, ey, ez;
        public float nx, ny, nz;
        public bool env;
        public string wpn;
    }

    [Serializable]
    public class NetHitMsg
    {
        public string type = "hit";
        public float dmg;
        public int zone;
        public string wpn;
        public float hx, hy, hz;
    }

    [Serializable]
    public class NetHpMsg
    {
        public string type = "hp";
        public int hp;
        public int arm;
        public bool dead;
    }

    [Serializable]
    public class NetKillMsg
    {
        public string type = "kill";
        public string wpn;
        public bool hs;
    }

    [Serializable]
    public class NetGrenadeMsg
    {
        public string type = "grenade";
        public float sx, sy, sz;
        public float vx, vy, vz;
    }

    [Serializable]
    public class NetFlagSyncMsg
    {
        public string type = "flag";
        public int blueState;   // 0=home, 1=carriedByBlue, 2=carriedByRed, 3=dropped
        public float bx, by, bz;
        public int redState;    // 0=home, 1=carriedByBlue, 2=carriedByRed, 3=dropped
        public float rx, ry, rz;
        public string eventMsg;
        public int eventTeam;   // 0=blue, 1=red, -1=neutral
        public bool playCaptureSfx;
    }

    [Serializable]
    public class NetMatchSyncMsg
    {
        public string type = "match_sync";
        public int phase;
        public float timeRemaining;
        public int blueScore;
        public int redScore;
    }
}
