// File: MenuUiTests.cs
// Description: Opens every menu, submenu and drop-down with real clicks, because a menu that is only inspected can still crash when opened.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using FluentAssertions;
using Xunit;

namespace SymphoniaLegato.Desktop.Tests;

public sealed class MenuUiTests
{
    [AvaloniaTheory]
    [InlineData(false), InlineData(true)]
    public void EveryMenu_OpensWithAClick(bool withRecentFiles)
    {
        using var ui = new UiHarness();
        if (withRecentFiles)
        {
            ui.Vm.RecentFiles.Add(@"C:\Music\one.enscore");
            ui.Vm.RecentFiles.Add(@"C:\Music\two.enscore");
            ui.Pump();
        }
        var menus = ui.Window.GetVisualDescendants().OfType<Menu>().Single().Items.OfType<MenuItem>().ToList();
        menus.Should().HaveCountGreaterThan(5);
        foreach (var menu in menus)
        {
            ui.Click(menu);
            menu.IsSubMenuOpen.Should().BeTrue($"{menu.Header} was clicked");
            if (menu == menus[0]) ui.Screenshot($"menu-file-{withRecentFiles}");
            foreach (var sub in menu.Items.OfType<MenuItem>().Where(i => i.ItemCount > 0))
            {
                sub.IsSubMenuOpen = true;
                ui.Pump();
                sub.IsSubMenuOpen = false;
            }
            menu.Close();
            ui.Pump();
        }
    }

    [AvaloniaFact]
    public void RecentFiles_ListsTheFiles_AndEachOpensItsOwn()
    {
        using var ui = new UiHarness();
        ui.Vm.RecentFiles.Add(@"C:\Music\one.enscore");
        ui.Pump();
        var file = ui.Window.GetVisualDescendants().OfType<Menu>().Single().Items.OfType<MenuItem>().First();
        ui.Click(file);
        var recent = file.Items.OfType<MenuItem>().Single(i => i.Header as string == "Recent _Files");
        recent.Command.Should().BeNull("only the files in it can be opened");
        recent.IsSubMenuOpen = true;
        ui.Pump();
        var entry = (MenuItem)recent.ContainerFromIndex(0)!;
        entry.Header.Should().Be(@"C:\Music\one.enscore");
        entry.CommandParameter.Should().Be(@"C:\Music\one.enscore");
        entry.Command.Should().BeSameAs(ui.Vm.OpenRecentCommand);
    }

    [AvaloniaFact]
    public void EveryToolbarDropDown_Opens()
    {
        using var ui = new UiHarness();
        var buttons = ui.Window.GetVisualDescendants().OfType<Button>().Where(b => b.Flyout is not null && b.IsEffectivelyVisible).ToList();
        buttons.Should().HaveCountGreaterThan(3);
        foreach (var button in buttons)
        {
            ui.Click(button);
            button.Flyout!.IsOpen.Should().BeTrue($"{button.Content} was clicked");
            button.Flyout.Hide();
            ui.Pump();
        }
    }
}
