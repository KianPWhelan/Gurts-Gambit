using UnityEngine;
using UnityEngine.AI;

// Resolves NavMesh agent type IDs by their name in Window > AI > Navigation (Agent Types). Unity generates the ID
// for custom types, so it is looked up by name instead of being hardcoded.
public static class NavAgentTypes
{
    public const string MiniGurtName = "MiniGurt";
    public const int Humanoid = 0;

    private static int miniGurtId = int.MinValue;
    private static bool warned;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        miniGurtId = int.MinValue;
        warned = false;
    }

    // Falls back to Humanoid (with one warning) if the "MiniGurt" agent type does not exist, so nothing breaks.
    public static int MiniGurt
    {
        get
        {
            if (miniGurtId == int.MinValue) miniGurtId = TryFind(MiniGurtName, out int id) ? id : Humanoid;
            if (miniGurtId == Humanoid && !warned)
            {
                warned = true;
                Debug.LogWarning($"NavAgentTypes: no NavMesh agent type named \"{MiniGurtName}\" was found; Mini Gurts will use Humanoid.");
            }
            return miniGurtId;
        }
    }

    public static bool HasMiniGurtType => MiniGurt != Humanoid;

    public static bool TryFind(string agentTypeName, out int agentTypeId)
    {
        int count = NavMesh.GetSettingsCount();
        for (int i = 0; i < count; i++)
        {
            NavMeshBuildSettings settings = NavMesh.GetSettingsByIndex(i);
            if (NavMesh.GetSettingsNameFromID(settings.agentTypeID) == agentTypeName)
            {
                agentTypeId = settings.agentTypeID;
                return true;
            }
        }

        agentTypeId = Humanoid;
        return false;
    }

    public static NavMeshQueryFilter Filter(int agentTypeId, int areaMask = NavMesh.AllAreas)
    {
        return new NavMeshQueryFilter { agentTypeID = agentTypeId, areaMask = areaMask };
    }

    public static NavMeshQueryFilter MiniGurtFilter(int areaMask = NavMesh.AllAreas) => Filter(MiniGurt, areaMask);
}
