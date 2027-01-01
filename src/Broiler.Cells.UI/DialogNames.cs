using Broiler.UI.ColorDialog.Standard;
using Broiler.UI.FileDialog.Standard;
using Broiler.UI.SpinBox.Standard;

namespace Broiler.Cells.UI;

/// <summary>Names the fields of the toolkit's dialogs, which draw their labels where a screen reader does not find them.</summary>
internal static class DialogNames
{
    public static void Add(StandardFileDialog dialog)
    {
        dialog.PlacesList.AccessibleName = "Places";
        dialog.DirectoriesList.AccessibleName = "Folders";
        dialog.FilesList.AccessibleName = "Files";
        dialog.FileNameEdit.AccessibleName = "File name";

        // The list reports no value, so the choice is part of its name.
        void NameType() => dialog.FileTypeComboBox.AccessibleName = $"File type: {dialog.FileTypeComboBox.SelectedItem?.Text}";
        dialog.FileTypeComboBox.SelectionChanged += (_, _) => NameType();
        NameType();
    }

    public static void Add(StandardColorDialog dialog)
    {
        foreach (var box in dialog.Children.OfType<StandardSpinBox>())
            foreach (var edit in box.Children)
                edit.AccessibleName = box.AccessibleName;
    }
}
