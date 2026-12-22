namespace StreamDecky.Models;

public class DeckPage
{
    public const int MinRows = 1;
    public const int MaxRows = 10;
    public const int MinColumns = 1;
    public const int MaxColumns = 10;
    public const int MaxButtonsPerPage = MaxRows * MaxColumns;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Page 1";
    public int Rows { get; set; } = 3;
    public int Columns { get; set; } = 5;
    /// <summary>The page's own colour on its overlay tab; empty for the profile's tab colours.</summary>
    public string TabColor { get; set; } = string.Empty;
    public List<ButtonConfig> Buttons { get; set; } = new();
    // Legacy field kept for profile backward compatibility. Notes now live in DeckProfile.NotePages.
    public List<StickyNote> StickyNotes { get; set; } = new();

    /// <summary>
    /// Applies the grid size and adds empty buttons until the grid is full. Buttons beyond
    /// the grid are kept, so they are back when it grows again.
    /// </summary>
    public void EnsureButtonCount(int? rows = null, int? columns = null)
    {
        if (string.IsNullOrWhiteSpace(Id))
            Id = Guid.NewGuid().ToString("N");

        Rows = Math.Clamp(rows ?? Rows, MinRows, MaxRows);
        Columns = Math.Clamp(columns ?? Columns, MinColumns, MaxColumns);
        StickyNotes ??= new List<StickyNote>();
        TabColor ??= string.Empty;

        while (Buttons.Count < Rows * Columns)
            Buttons.Add(new ButtonConfig());
        if (Buttons.Count > MaxButtonsPerPage)
            Buttons.RemoveRange(MaxButtonsPerPage, Buttons.Count - MaxButtonsPerPage);
    }
}
