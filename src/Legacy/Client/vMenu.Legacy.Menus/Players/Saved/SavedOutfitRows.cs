using CitizenFX.Core;
using CitizenFX.Core.Native;

using vMenu.Enhanced.Localization;
using vMenu.Enhanced.MenuFramework;
using vMenu.Enhanced.Menus.Players.Appearance;
using vMenu.Enhanced.Menus.Saved;

using PlayerAppearancePermissions = vMenu.Enhanced.Data.Permissions.Menus.PlayerAppearance;

using vMenu.Legacy.Hosting;

using vMenu.Enhanced.BrokenNatives;

namespace vMenu.Enhanced.Menus.Players.Saved;

// The Saved Outfits page under Player Appearance. Every outfit goes on through
// PedAppearanceWriter.ApplyClothing, which never touches head blend, face, hair or tattoos.
internal static class SavedOutfitRows
{
    private const int NameLength = 40;

    private static SavedOutfit? _selected;

    private static DetachedMenu? _detail;

    internal static void Build(MenuBuilder menu)
    {
        _detail = menu.AddDetachedMenu(
            MenuText.From(() => _selected?.Name ?? string.Empty),
            MenuText.Key(Loc.PlayerAppearance.SavedOutfitsSubtitle),
            _ => { },
            PlayerAppearancePermissions.SavedOutfits);

        _detail.Builder.OnOpened = _ => _detail.Builder.ReplaceEntries(DetailRows());

        menu.AddRange(RootRows());

        menu.OnOpened = _ => menu.ReplaceEntries(RootRows());
    }

    private static List<MenuEntry> RootRows()
    {
        var rows = new List<MenuEntry>
        {
            new ButtonEntry(Loc.PlayerAppearance.SaveOutfit)
            {
                Gate = PlayerAppearancePermissions.SavedOutfits,
                OnSelectedAsync = _ => SaveAsync(),
            },
        };

        var outfits = SavedOutfitStore.All();

        foreach (var outfit in outfits)
        {
            var current = outfit;
            var name = MenuText.Literal(current.Name);

            rows.Add(new ButtonEntry
            {
                Text = name,
                Description = MenuText.Key(Loc.PlayerAppearance.OutfitRowDescription, ("name", name)),
                Gate = PlayerAppearancePermissions.SavedOutfits,
                OnSelected = _ =>
                {
                    _selected = current;

                    _detail?.Open();
                },
            });
        }

        if (outfits.Count == 0)
        {
            rows.Add(new ButtonEntry(Loc.PlayerAppearance.NoOutfits));
        }

        return rows;
    }

    private static List<MenuEntry> DetailRows()
    {
        if (_selected is not { } outfit)
        {
            return [new ButtonEntry(Loc.PlayerAppearance.NoOutfits)];
        }

        var name = MenuText.Literal(outfit.Name);

        return
        [
            new ButtonEntry(Loc.PlayerAppearance.OutfitWear)
            {
                Gate = PlayerAppearancePermissions.SavedOutfits,
                OnSelected = _ => Wear(outfit),
            },
            new ConfirmButtonEntry(Loc.PlayerAppearance.OutfitReplace)
            {
                ConfirmationDescription = MenuText.Key(Loc.PlayerAppearance.OutfitReplaceConfirm, ("name", name)),
                Gate = PlayerAppearancePermissions.SavedOutfits,
                OnConfirmed = _ => Report(Store(outfit.Name, replacing: true), outfit.Name),
            },
            new ConfirmButtonEntry(Loc.PlayerAppearance.OutfitDelete)
            {
                ConfirmationDescription = MenuText.Key(Loc.PlayerAppearance.OutfitDeleteConfirm, ("name", name)),
                Gate = PlayerAppearancePermissions.SavedOutfits,
                OnConfirmed = _ => Delete(outfit),
            },
        ];
    }

    private static async Task SaveAsync()
    {
        if (await UserInput.GetTextAsync(MenuText.Key(Loc.PlayerAppearance.OutfitNamePrompt), NameLength) is not { } typed)
        {
            return;
        }

        var name = typed.Trim();

        if (name.Length == 0)
        {
            return;
        }

        Report(Store(name, replacing: false), name);
    }

    private static SaveOutcome Store(string name, bool replacing)
    {
        var ped = API.PlayerPedId();

        return SavedOutfitStore.Save(name, NativeFixer.GetEntityModel(ped), PedAppearanceReader.ReadOutfit(ped), replacing);
    }

    private static void Report(SaveOutcome outcome, string name)
    {
        var named = MenuText.Literal(name);

        switch (outcome)
        {
            case SaveOutcome.Saved:
                Notifications.Success(MenuText.Key(Loc.PlayerAppearance.OutfitSaved, ("name", named)));
                break;
            case SaveOutcome.NameTaken:
                Notifications.Error(MenuText.Key(Loc.PlayerAppearance.OutfitNameTaken, ("name", named)));
                break;
            default:
                Notifications.Error(MenuText.Key(Loc.PlayerAppearance.OutfitSaveFailed, ("name", named)));
                break;
        }
    }

    private static void Wear(SavedOutfit outfit)
    {
        var ped = API.PlayerPedId();
        var named = MenuText.Literal(outfit.Name);

        if (outfit.ModelHash != 0 && outfit.ModelHash != NativeFixer.GetEntityModel(ped))
        {
            Notifications.Warning(MenuText.Key(Loc.PlayerAppearance.OutfitWrongModel, ("name", named)));

            return;
        }

        PedAppearanceWriter.ApplyClothing(ped, outfit.Outfit);

        Notifications.Success(MenuText.Key(Loc.PlayerAppearance.OutfitWorn, ("name", named)));
    }

    private static void Delete(SavedOutfit outfit)
    {
        SavedOutfitStore.Delete(outfit.Name);

        _selected = null;

        Notifications.Success(MenuText.Key(Loc.PlayerAppearance.OutfitDeleted, ("name", MenuText.Literal(outfit.Name))));

        _detail?.Menu.GoBack();
    }
}
