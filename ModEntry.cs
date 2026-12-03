using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;

namespace LeafyStart;

[ModInitializer(nameof(Initialize))]
public static class ModEntry
{
    public static void Initialize()
    {
        new Harmony("leafystart.opening").PatchAll(typeof(ModEntry).Assembly);
        GD.Print("[LeafyStart] 树叶药膏开局已加载");
    }
}
