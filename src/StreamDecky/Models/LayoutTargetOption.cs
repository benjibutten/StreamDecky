using CommunityToolkit.Mvvm.ComponentModel;

namespace StreamDecky.Models;

public partial class LayoutTargetOption : ObservableObject
{
    public string Id { get; init; } = string.Empty;

    [ObservableProperty]
    private string _label = string.Empty;

    public override string ToString() => Label;
}
