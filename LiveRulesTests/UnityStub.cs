// SaveData.Migrate na main volá UnityEngine.Debug. Test beží mimo Unity.
namespace UnityEngine
{
    public static class Debug
    {
        public static void LogWarning(string message) { }
    }
}
