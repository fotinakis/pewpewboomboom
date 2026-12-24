namespace PewPewBoomBoom.App.ViewModels;

/// <summary>An item the user is holding. The lists show an empty slot where it will land.</summary>
public interface IDrag
{
    /// <summary>The row that marks where the item lands when it is let go now.</summary>
    object Slot { get; }

    /// <summary>Lets go. The slot stays empty until <see cref="Settle"/>.</summary>
    void Drop();

    /// <summary>Puts everything back. The slot stays empty until <see cref="Settle"/>.</summary>
    void Cancel();

    /// <summary>Fills the slot, once the item has arrived there.</summary>
    void Settle();
}
