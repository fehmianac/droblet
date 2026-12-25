namespace Domain.Options;

/// <summary>
/// Çocuk dolabı (request 2026-12-23 §1, docs/api/kids.md §2). SSM api/Kids and worker/Kids (the same JSON). Owner decision
/// (2026-12-25): on in every stage, prod included. The age range and the parent text are placeholders until a lawyer sets them
/// ([HUKUK ONAYI]); <see cref="ConsentTextVersion"/> changes with the text.
/// </summary>
public sealed class KidsOptions
{
    public const string Section = "Kids";

    /// <summary>Parents may open child profiles. Off: 422 kids_not_available on create; existing profiles keep working.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// AI recognition of item photos on a child profile (one call on Ai:FastTextModel; a photo showing a person is refused and
    /// deleted). Off: a photo is kept without AI (the form opens empty) — the catalog and manual entry always work.
    /// </summary>
    public bool RecognitionEnabled { get; set; } = true;

    /// <summary>[HUKUK ONAYI] Placeholder age range of a child profile (years, by birth year).</summary>
    public int MinAge { get; set; } = 3;
    public int MaxAge { get; set; } = 12;

    /// <summary>Version of the parent declaration shown when a profile is opened ([HUKUK ONAYI] draft).</summary>
    public string ConsentTextVersion { get; set; } = "2026-12-25-taslak";

    public int MaxProfiles { get; set; } = 5;
    public int MaxItemsPerChild { get; set; } = 500;
    public int MaxWishesPerChild { get; set; } = 100;
    public int MaxFriendsPerChild { get; set; } = 30;
    public int FriendCodeDays { get; set; } = 7;

    /// <summary>Wrong parent PINs before the PIN is locked for <see cref="PinLockMinutes"/>.</summary>
    public int PinMaxAttempts { get; set; } = 5;
    public int PinLockMinutes { get; set; } = 15;
}
