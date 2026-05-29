using UnityEditor;
using UnityEditor.Build;

public class DisableManagedStripping
{
    public static string Execute()
    {
        var target = NamedBuildTarget.Standalone;
        var before = PlayerSettings.GetManagedStrippingLevel(target);
        PlayerSettings.SetManagedStrippingLevel(target, ManagedStrippingLevel.Disabled);
        AssetDatabase.SaveAssets();
        var after = PlayerSettings.GetManagedStrippingLevel(target);
        return $"Stripping level: {before} → {after}";
    }
}
