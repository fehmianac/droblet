namespace Domain.Enum;

// E8 — store / content
public enum PriceBand { HighStreet, LuxuryTouch }

public enum ProductCategory
{
    Tshirt, Shirt, Blouse, Knitwear, Sweatshirt, Jacket, Coat, Trousers, Jeans, Skirt, Shorts, Dress,
    Shoes, Bag, Accessory, Swimwear, Skiwear, Activewear,
    // Beauty (request 2026-12-23 §4): never an outfit piece (CatalogRules.IsBeauty). Nail polish is makeup.
    Makeup, Skincare, Fragrance, Haircare, Bodycare,
    // Çocuk dolabı (request 2026-12-23 §1.1): never an adult outfit piece and never in the adult store (CatalogRules.IsKids).
    // Kids cosmetics are listed only with an age (AgeMin).
    KidsClothing, KidsShoes, Plush, Figure, KidsBag, HairAccessory, KidsCosmetics,
}

/// <summary>Outfit position a catalog category fills (screen 23: Üst, Alt, Dış giyim, Ayakkabı, Çanta).</summary>
public enum ProductSlot { Top, Bottom, Outerwear, Shoes, Bag, OnePiece, Accessory }

public enum ContentCollectionKind { Creator, Series }

/// <summary>Akış F1 author of an editor post: the Droblet Edit desk or a selected stylist (placeholder names only, A-7).</summary>
public enum FeedAuthorKind { Edit, Stylist, User }

/// <summary>FeedPostDto.kind: editor = admin content (and the weekly-edit fallback), user = a look shared by its owner (Akış F2).</summary>
public enum FeedPostKind { Editor, User }

/// <summary>Where a look referenced by a cart line / click / conversion lives.</summary>
public enum LookRefKind { Edit, Collection, User, FeedPost }   // FeedPost: an Akış post (owner decision 2026-11-22); appended so stored values keep their meaning

public enum WardrobePromptStatus { None, Pending, Accepted, Dismissed }

/// <summary>How a product got on the watch list: the user's own tap, or the 48-hour "no purchase after the brand visit" rule.</summary>
public enum WatchOrigin { User, Auto }

// E9 — social
public enum ShareChannel { Whatsapp, Pinterest, Link }

public enum ShareTargetKind { App, Profile, Look, Product, Edit }

/// <summary>Decision 8: the viewer's follow of another account — none, a pending request, or an accepted follow.</summary>
public enum FollowState { None, Requested, Following }

public enum ReportReason { Spam, Inappropriate, Harassment, Impersonation, MinorSafety, Other }

public enum ReportTargetKind { Profile, Look, Item }

public enum ReportStatus { Open, Resolved }

public enum ReportResolution { Dismissed, ContentRemoved, UserWarned, UserSuspended }

// E11 — settings
public enum DevicePlatform { Ios, Android }

// Weather
public enum WeatherCondition { Clear, PartlyCloudy, Cloudy, Fog, Drizzle, Rain, Snow, Showers, Thunderstorm, Unknown }
