using vMenu.Enhanced.Data.Appearance;
using vMenu.Enhanced.Menus.Players.Appearance;
using vMenu.Enhanced.Menus.Saved;
using vMenu.Enhanced.Storage;

namespace vMenu.Enhanced.Menus.Players.Saved;

// A player's own clothing presets, kept on their machine like saved peds. Only clothes and props are
// ever stored, never the head or hair slots, so wearing one cannot change who the character is.
//
// A class rather than a record: generated equality reaches for EqualityComparer<T>.Default, which
// the client sandbox refuses to load.
public sealed class SavedOutfit
{
    // Raise when the shape below changes, so an older build refuses to overwrite a save it cannot read.
    public const int SchemaVersion = 1;

    public string Name { get; set; } = string.Empty;

    // The model it was saved on. Drawable ids mean different pieces on a different model, so wearing it
    // on another one is refused rather than dressing the player in something random.
    public uint ModelHash { get; set; }

    public PedOutfit Outfit { get; set; } = new();
}

public static class SavedOutfitStore
{
    public const string Prefix = "vmenu_outfit_";

    public static List<SavedOutfit> All()
    {
        var outfits = new List<SavedOutfit>();

        foreach (var key in KvpStore.Keys(Prefix))
        {
            if (KvpStore.TryRead<SavedOutfit>(key, KvpValueType.Json, SavedOutfit.SchemaVersion, out var outfit, out _)
                && outfit is not null)
            {
                outfits.Add(outfit);
            }
        }

        outfits.Sort(static (left, right) => string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase));

        return outfits;
    }

    public static bool Exists(string name) =>
        KvpStore.TryRead<SavedOutfit>(Prefix + name, KvpValueType.Json, SavedOutfit.SchemaVersion, out _, out _);

    public static SaveOutcome Save(string name, uint model, PedOutfit worn, bool replacing)
    {
        if (!replacing && Exists(name))
        {
            return SaveOutcome.NameTaken;
        }

        var outfit = new SavedOutfit
        {
            Name = name,
            ModelHash = model,
            Outfit = ClothingOnly(worn),
        };

        return KvpStore.TryWrite(Prefix + name, KvpValueType.Json, SavedOutfit.SchemaVersion, outfit)
            ? SaveOutcome.Saved
            : SaveOutcome.Refused;
    }

    public static void Delete(string name) => KvpStore.Delete(Prefix + name);

    // Strips the head and hair slots, so they are not even on disk.
    public static PedOutfit ClothingOnly(PedOutfit worn)
    {
        var outfit = new PedOutfit { Props = worn.Props };

        foreach (var component in worn.Components)
        {
            if (PedComponentSlots.IsClothing(component.Slot))
            {
                outfit.Components.Add(component);
            }
        }

        return outfit;
    }
}
