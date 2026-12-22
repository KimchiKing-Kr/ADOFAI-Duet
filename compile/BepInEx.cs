// Used only by the shared check. A release build references the official BepInEx files instead.
namespace BepInEx
{
    public class BepInPlugin : System.Attribute { public BepInPlugin(string id, string name, string version) { } }
    public class BaseUnityPlugin : UnityEngine.MonoBehaviour { protected Logging.ManualLogSource Logger => null; }
}
namespace BepInEx.Logging
{
    public class ManualLogSource { public void LogInfo(object data) { } public void LogError(object data) { } }
}
