using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Skin = global::Style;

sealed partial class Studio
{
    enum PetAction { Browse, Save, Remove, Switch }
    PetAction petAction;
    string previousPet, switchTo, writeError;
    bool savedTab;
    Button originals, saved, savePet, removePet, surprise, accept, cancel;
    Border segments, editor;
    StackPanel commands;
    readonly TextBlock status = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 12, Margin = new Thickness(0,0,8,0), TextTrimming = TextTrimming.CharacterEllipsis };
    readonly TextBlock question = new TextBlock { FontWeight = FontWeights.SemiBold, FontSize = 14, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock message = new TextBlock { FontSize = 12, Margin = new Thickness(0,4,0,0), TextWrapping = TextWrapping.Wrap };
    readonly Image portrait = new Image { Width = 82, Height = 82, Margin = new Thickness(0,0,15,0) };
    readonly TextBox petName = new TextBox { MaxLength = 40, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(8,0,8,0), VerticalContentAlignment = VerticalAlignment.Center };
    Border nameBox;

    FrameworkElement BuildShelf()
    {
        var foot = new StackPanel();
        var bar = new DockPanel { Margin = new Thickness(20,10,20,8) };
        var tabsRow = new StackPanel { Orientation = Orientation.Horizontal };
        tabsRow.Children.Add(originals = Pill("", () => Browse(false), false));
        tabsRow.Children.Add(saved = Pill("", () => Browse(true), false));
        segments = new Border { CornerRadius = new CornerRadius(17), Padding = new Thickness(3), Child = tabsRow };
        bar.Children.Add(segments);
        commands = new StackPanel { Orientation = Orientation.Horizontal };
        commands.Children.Add(surprise = Pill("", () => LoadPet(null), false));
        commands.Children.Add(removePet = Pill("", () => BeginPet(PetAction.Remove), false));
        commands.Children.Add(savePet = Pill("", () => BeginPet(PetAction.Save), false));
        foreach(Button b in commands.Children) b.Margin = new Thickness(7,0,0,0);
        DockPanel.SetDock(commands, Dock.Right); bar.Children.Add(commands);
        status.TextAlignment = TextAlignment.Right;
        bar.Children.Add(status); foot.Children.Add(bar);

        var area = new Grid { Height = 124 };
        shelf.Content = gallery;
        shelf.PreviewMouseWheel += (o,e) => { shelf.ScrollToHorizontalOffset(shelf.HorizontalOffset-e.Delta); e.Handled=true; };
        area.Children.Add(shelf);
        var row = new DockPanel();
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        actions.Children.Add(cancel = Pill("", () => Browse(savedTab), false));
        actions.Children.Add(accept = Pill("", ConfirmPet, false));
        accept.Margin = new Thickness(8,0,0,0);
        DockPanel.SetDock(actions,Dock.Right); row.Children.Add(actions);
        row.Children.Add(portrait);
        var fields = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0,0,12,0) };
        fields.Children.Add(question);
        nameBox = new Border { Background = Toy.B("FFFFFF",.85), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Child = petName, Height = 32, Margin = new Thickness(0,4,0,0) };
        fields.Children.Add(nameBox);
        fields.Children.Add(message);
        row.Children.Add(fields);
        editor = new Border { Child = row, Margin = new Thickness(20,0,20,17), Padding = new Thickness(16,0,18,0), CornerRadius = new CornerRadius(16) };
        area.Children.Add(editor); foot.Children.Add(area);
        petName.TextChanged += (o,e) => { writeError = null; ValidatePet(); };
        petName.KeyDown += (o,e) => { if(e.Key == Key.Enter) { e.Handled = true; if(accept.IsEnabled)ConfirmPet(); } };
        PreviewKeyDown += (o,e) => { if(e.Key == Key.Escape && petAction != PetAction.Browse && toolKind==null && !e.Handled) { e.Handled=true; Browse(savedTab); } };
        return foot;
    }

    void Browse(bool mine)
    {
        if(savedTab != mine) shelf.ScrollToLeftEnd();
        savedTab = mine; petAction = PetAction.Browse; writeError = null;
        RefreshShelf();
    }
    public void LoadPet(string id)
    {
        CloseTool();
        if(model.Dirty) { switchTo=id; BeginPet(PetAction.Switch); return; }
        if(id == null) model.Surprise(); else model.Select(id);
    }
    void BeginPet(PetAction action)
    {
        if(action == PetAction.Save && applyColour!=null) {
            applyColour();
            if(applyColour!=null)return;
        }
        CloseTool();
        writeError = null; petAction = action;
        if(action == PetAction.Save) petName.Text = model.Current.Title;
        RefreshShelf();
        if(action == PetAction.Save) { petName.Focus(); petName.SelectAll(); }
        else cancel.Focus();
    }
    void ConfirmPet()
    {
        var op = petAction;
        petAction = PetAction.Browse;
        if(op == PetAction.Save) writeError = model.SavePet(petName.Text);
        else if(op == PetAction.Remove) writeError = model.DeletePet(model.Current.id) ? null : "pets.failed";
        else if(op == PetAction.Switch) { if(switchTo == null) model.Surprise(); else model.Select(switchTo); }
        if(writeError != null) { petAction = op; RefreshShelf(); return; }
        if(op == PetAction.Save || op == PetAction.Remove) { shelf.ScrollToLeftEnd(); Browse(true); }
        else RefreshShelf();
    }
    void ValidatePet()
    {
        if(petAction != PetAction.Save) return;
        var error = model.ValidateName(petName.Text);
        accept.IsEnabled = error == null;
        accept.Content = L(model.IsUpdate(petName.Text) ? "pets.update" : "pets.save");
        message.Text = (writeError ?? error) == null ? "" : L(writeError ?? error);
        message.Visibility = message.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        nameBox.BorderBrush = error == null ? Gold : Toy.B("A4233B");
    }
    void RefreshShelf()
    {
        var current = model.Current;
        if(previousPet != current.id) {
            if(savedTab != model.LoadedPet) shelf.ScrollToLeftEnd();
            previousPet = current.id; savedTab = model.LoadedPet;
            petAction = PetAction.Browse; writeError = null;
        }
        void Paint(Button b, string label, bool on = false, bool tabButton = false)
        {
            b.Content = label; b.Background = on ? Gold : tabButton ? Brushes.Transparent : Card;
            b.Foreground = on ? Ink : Dark;
            b.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
        }
        segments.Background = Card;
        Paint(originals,L("pets.built"),!savedTab,true);
        Paint(saved,L("pets.saved") + (model.custom.Count == 0 ? "" : " · " + model.custom.Count),savedTab,true);
        Paint(surprise,L("gallery.surprise"));
        Paint(savePet,L("pets.save"),true);
        Paint(removePet,L("gallery.delete"));
        removePet.Visibility = savedTab && model.LoadedPet ? Visibility.Visible : Visibility.Collapsed;
        status.Text = model.Dirty ? L("pets.dirty") : "";
        status.Foreground = Toy.B("111111",.7);
        bool browsing = petAction == PetAction.Browse;
        bool blank = browsing && savedTab && model.custom.Count == 0;
        commands.Visibility = browsing ? Visibility.Visible : Visibility.Collapsed;
        shelf.Visibility = browsing && !blank ? Visibility.Visible : Visibility.Collapsed;
        editor.Visibility = shelf.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        if(editor.Visibility == Visibility.Visible)
        {
            editor.Background = Card;
            bool saving = petAction == PetAction.Save, deleting = petAction == PetAction.Remove;
            var target = deleting ? model.custom.First(x=>x.id==current.id) :
                petAction == PetAction.Switch && switchTo != null ? model.Originals.Concat(model.custom).First(x=>x.id==switchTo) : current;
            portrait.Source = Thumb(target);
            Paint(cancel,L("pets.cancel")); cancel.Background = Page;
            Paint(accept,L(deleting ? "gallery.delete" : "pets.switch"),true);
            accept.IsEnabled = true;
            cancel.Visibility = accept.Visibility = blank ? Visibility.Collapsed : Visibility.Visible;
            nameBox.Visibility = saving ? Visibility.Visible : Visibility.Collapsed;
            AutomationProperties.SetName(petName,L("edit.name"));
            question.Text = blank ? L(model.LibraryReadable ? "pets.empty" : "pets.failed") : saving ? L("edit.name") :
                deleting ? L("pets.remove","name",target.Title) : L("pets.discard");
            message.Foreground = blank ? Toy.B("111111",.7) : Toy.B("96233C");
            message.Text = blank && model.LibraryReadable ? L("pets.hint") : writeError == null ? "" : L(writeError);
            message.Visibility = message.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            ValidatePet();
            return;
        }
        var pets = savedTab ? model.custom.AsEnumerable().Reverse() : model.Originals;
        string key = model.set.look + ":" + savedTab + ":" + current.id + ":" + model.LibraryRevision;
        if(listed == key) return;
        listed = key; gallery.Children.Clear();
        foreach(Skin pet in pets) {
            bool on = pet.id == current.id;
            var c = new StackPanel { MinWidth = 78, MaxWidth = pet.IsBuiltin ? 156 : 92 };
            c.Children.Add(new Image { Source = Thumb(pet), Width = 72, Height = 72 });
            c.Children.Add(new TextBlock { Text = pet.Title, FontSize = 11.5, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal, Foreground = on ? Ink : Dark });
            var b = new Button { Content = c, Style = (System.Windows.Style)Look["tile"], Margin = new Thickness(0,0,8,0), Background = on ? Gold : Card, ToolTip = L("pets.load")+" · "+pet.Title };
            AutomationProperties.SetName(b,pet.Title);
            b.Click += (o,e) => LoadPet(pet.id); gallery.Children.Add(b);
        }
    }
}
