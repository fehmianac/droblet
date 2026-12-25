# Çocuk dolabı — kids closet (K)

Request PDF 2026-12-23 §1 and §10. A closet for children apart from the adult wardrobe: clothes and the things children
collect and want to show their friends. Canvas page **"Çocuk dolabı"** (boards `CocukProfiller` … `CocukKatalog`).
Shared conventions: [README](README.md) (camelCase JSON and enum strings, ProblemDetails with a snake_case `code`).

> **Legal status: draft.** The age range and every parent-facing text of this feature are placeholders marked
> `[HUKUK ONAYI]` until a lawyer sets them (handoff README §15). Owner decision (2026-12-25): the feature is **on in every
> stage, prod included** (`Kids:Enabled` true) — the placeholder text must be replaced before launch.

## 1. Model

- A **child profile** belongs to the parent's account (the parent's tenant). The child has **no sign-in, no e-mail, no
  photo**: the avatar is one of six illustrations (`bear`, `bunny`, `fox`, `whale`, `star`, `cloud`). Only the parent opens,
  edits and deletes profiles.
- Every row lives in a partition of the parent's tenant (`ChildProfileEntity`, `KidItemEntity`, `KidWishEntity`,
  `KidFriendEntity`, `KidHeartEntity`, `KidsParentEntity`) and goes with the account (DeletionPlan) and into
  "Verilerimi indir" (the friend's tenant id is not exported). The twins in a friend's partitions (the friendship row, hearts a
  child left) are removed first by the cross-tenant cleanup.
- **Never a price on the child side.** `KidItemDto`, `KidProductDto`, `KidWishDto`, `KidShelfDto` and everything a friend
  sees have no price, price band, value or link field at all; the kids catalog sorts newest first only. The parent's wish
  list (`GET v1/tenant/kids/wish`) is the only kids answer with the catalog `ProductDto` (price) — for "Satın al".
- **No AI image of a child.** There is no try-on, no body / face photo, no palette and no stylist on a child profile; an
  outfit is a piece collage (§6). Item photos are recognised (§5), never a photo of a person.

## 2. Configuration (`Kids:*`)

SSM `api/Kids`, `worker/Kids` (same JSON), every stage the same.

| Key | Value | Meaning |
|---|---|---|
| `Enabled` | `true` | Parents may open profiles. Off: `422 kids_not_available` on create; existing profiles keep working. |
| `RecognitionEnabled` | `true` | AI recognition of item photos (Ai:FastTextModel). Off: the photo is kept without AI (empty form); the worker re-checks. |
| `MinAge` / `MaxAge` | `3` / `12` | **[HUKUK ONAYI] placeholder** age range, by birth year (`422 child_age_out_of_range`). |
| `ConsentTextVersion` | `2026-12-25-taslak` | Version of the parent declaration; the app sends it back (`409 consent_version_outdated`). |
| `MaxProfiles` | 5 | Child profiles per parent. |
| `MaxItemsPerChild` / `MaxWishesPerChild` / `MaxFriendsPerChild` | 500 / 100 / 30 | Limits. |
| `FriendCodeDays` | 7 | Lifetime of a friend code. |
| `PinMaxAttempts` / `PinLockMinutes` | 5 / 15 | Wrong PINs before the PIN locks, and for how long. |

`GET v1/config` gains `"kids": { "enabled": true, "minAge": 3, "maxAge": 12, "consentTextVersion": "2026-12-25-taslak", "avatars": [ … ] }`.

## 3. Child mode (server-enforced)

The app switches to a child profile from Profil › Çocuk dolabı ("Dolabını aç") or the profile switcher ("Kimin dolabı?") and
from then on sends every kids request (and the item photo upload) with the parent's token **and** `X-Droblet-Child: {childId}`;
the app's root layout opens only the child routes until the parent PIN ends child mode, and keeps it across restarts. With that
header (`ChildModeGuard`, one filter on every endpoint):

- allowed: the child's **own** kids routes (`{childId}` = the header), `GET v1/config`, `GET v1/tenant/profile`,
  `POST v1/auth/refresh`, `POST v1/tenant/item/upload-url` (item photo), `POST v1/tenant/kids/pin/verify`;
- parent routes (marked *parent* below) → `403 parent_only`;
- everything else — store, catalog, cart, checkout, purchases, entitlement, social (feed, people, follow, share, invite),
  try-on, photos, avatar, palette, stylist, looks, settings, account — → `403 child_mode_restricted`.

Leaving child mode asks the parent PIN (`POST v1/tenant/kids/pin/verify`, set with the first profile). The child uses the
parent's device, so the header is the app's promise; the PIN keeps a child from leaving it, and nothing reachable in child
mode can buy, pay, message, or show a price.

## 4. Profiles and PIN

| Method | Path | Body | Answer |
|---|---|---|---|
| GET | `v1/tenant/kids` *parent* | — | `200 { enabled, recognitionEnabled, hasPin, minAge, maxAge, consentTextVersion, maxProfiles, profiles: [ChildProfile] }` |
| POST | `v1/tenant/kids` *parent* | `{ name, birthYear, avatar, pin?, confirmParent, consentTextVersion }` | `201 ChildProfile`. `pin` (4 digits) required for the first profile (`422 pin_required`); `confirmParent` true (`422 parent_confirmation_required`). |
| GET | `v1/tenant/kids/{childId}` | — | `200 ChildProfile` |
| PUT | `v1/tenant/kids/{childId}` *parent* | `{ name?, avatar?, sharingEnabled?, baseVersion? }` | `200 ChildProfile` |
| DELETE | `v1/tenant/kids/{childId}` *parent* | — | `204`; closet + photos, wishes, friendships (both sides), hearts, the open code |
| POST | `v1/tenant/kids/pin/verify` | `{ pin }` | `204`; `403 pin_incorrect` + `attemptsLeft`; `429 pin_locked` + `lockedUntil`; `404 pin_required` |
| PUT | `v1/tenant/kids/pin` *parent* | `{ currentPin, newPin }` | same answers |

`ChildProfile` = `{ id, name, birthYear, age, avatar, sharingEnabled, counts: { items, collection, openWishes, friends }, version, createdAt }`.
`sharingEnabled` starts **false**: nothing is shown to friends until the parent switches it on.

**Parent declaration (placeholder, `[HUKUK ONAYI]`):** "Bu çocuğun ebeveyni ya da yasal velisiyim ve aydınlatma metnini
okudum. [HUKUK ONAYI]" with the link "Aydınlatma metni (taslak)". The accepted version and time are stored on the profile.
The app ships the sentence without the bracketed marker (its locale test forbids bracketed placeholders) and labels the
notice "(taslak)"; the marker lives here, in `mobile/src/i18n/features/*/kids.json` keys `kids.new.declaration` and
`kids.new.consentBody`, and in the handoff note until a lawyer replaces both.

## 5. Closet

Categories (`KidCategory`): `clothing` (sub-type `top`, `bottom`, `dress`, `outerwear`) · `shoes` · `plush` (Jellycat and other
toys) · `figure` (collectible figures, Pop Mart) · `bag` (`backpack`, `shoulder-bag`, `bag-charm`) · `hairAccessory` (`clip`,
`tiara`, `headband`) · `cosmetics` (kids cosmetics). Occasions (`daily`, `school`, `special`) for clothing and shoes only;
`series` for plush and figures only; `ageMin` required for cosmetics (`400 age_min_required`) and not above the child's age
(`422 kid_cosmetic_age_mismatch`). `shared` (shown to approved friends) only for plush, figures, bags and hair accessories —
clothing stays private.

| Method | Path | Body | Answer |
|---|---|---|---|
| GET | `v1/tenant/kids/{childId}/item` | — | saved pieces, newest first |
| GET | `v1/tenant/kids/{childId}/item/{id}` | — | piece or draft (poll while `recognizing`) |
| POST | `v1/tenant/kids/{childId}/item` | `{ uploadId, requestId?, manual? }` | `202` draft |
| POST | `v1/tenant/kids/{childId}/item/from-catalog` | `{ productId, shared?, occasions? }` | `201` piece |
| PUT | `v1/tenant/kids/{childId}/item/{id}` | `{ category, subtype?, occasions?, name?, brand?, series?, colors?, ageMin?, shared?, baseVersion? }` | `200` / `201` |
| DELETE | `v1/tenant/kids/{childId}/item/{id}` | — | `204` (photo and hearts go) |

`KidItem` = `{ id, childId, status, saved, category, subtype, occasions, name, brand, series, colors, ageMin, catalogProductId, imageUrl, shared, hearts, flaggedFields, failure, jobId, version, createdAt, updatedAt }`.

**Photo recognition.** `POST v1/tenant/item/upload-url`, then `POST …/item`. One job on the item worker reads the category
(incl. plush and figures), sub-type, name, brand, series, occasion and cosmetics age on **Ai:FastTextModel** — the beauty
bag's model, no new model or vendor (prompt keys `kids.recognize.instructions` / `.request`, schema `kid_item_recognition`,
usage operation `kid_item_recognition`). Same allowance as a wardrobe photo (402 `item_recognition_limit_reached`, 403
`premium_required`, 429 `ai_limit_reached`); a failed job uses none. `manual: true` (or `RecognitionEnabled` off) skips AI.

**Person photos (decision, 2026-12-25).** Recognition on a child profile is for **item photos only**. The app asks for the
item alone ("Yalnızca eşyayı çek. Fotoğrafta kimse olmasın"). The model is told to check for people first; when any person
or part of one is visible (`personVisible`) the worker **deletes the photo at once**, keeps nothing the model said, and the
draft fails with `failure: personInPhoto` (the app shows "Bu fotoğrafta bir kişi var … fotoğrafı sildik"). No image model
is ever called on a child profile, nothing is cleaned or generated. Owners who want no AI at all on child profiles switch
`Kids:RecognitionEnabled` off.

## 6. Koleksiyonum, Kombinim, kids catalog

- **GET `v1/tenant/kids/{childId}/collection`** → shelves `[{ id, brand, series, category, owned: [KidItem], missing: [{ productId, name, imageUrl, wished }], ownedCount, totalCount }]`.
  Plush and figures grouped by brand and series ("Jellycat rafım", "Pop Mart serim · The Monsters"). A series shelf lists the
  live catalog products of the same brand and `series` the child does not own as **missing** (owned = added from that product,
  or the same name); each can go to the wish list. No value or price.
- **GET `v1/tenant/kids/{childId}/outfit?occasion=school&seed=3`** → `{ occasion, pieces, missingSlots, seed }`. Rule based, no
  AI: a dress or a top + bottom of the occasion (clothing without an occasion counts as daily), shoes, then a bag (not a bag
  charm) and a hair accessory when there are any. **Toys, figures and cosmetics never enter**; bags and hair accessories may.
  `seed` gives another combination ("Başka kombin"). Shown as a piece collage — "Üzerimde gör" does not exist on a child profile.
- **GET `v1/tenant/kids/{childId}/catalog?category=&q=&pageToken=&limit=`** → `{ items: [KidProduct], pageToken, total }`. Kids
  products only, newest first; `KidProduct` = `{ id, brandId, brandName, name, category, series, ageMin, images, owned, wished }`
  (no price). Kids cosmetics are listed only with the maker's age.

## 7. Wish list → parent

| Method | Path | Body | Answer |
|---|---|---|---|
| GET | `v1/tenant/kids/{childId}/wish` | — | `[{ productId, status: open \| bought, product: KidProduct, createdAt }]` |
| POST | `v1/tenant/kids/{childId}/wish` | `{ productId }` | `201` (`200` when already open); `422 kid_wish_limit_reached` |
| DELETE | `v1/tenant/kids/{childId}/wish/{productId}` | — | `204` |
| GET | `v1/tenant/kids/wish` *parent* | — | every child's wishes: `[{ childId, childName, productId, status, product: ProductDto (price), createdAt }]` |
| PUT | `v1/tenant/kids/{childId}/wish/{productId}/status` *parent* | `{ status }` | `200` |

The child cannot buy: "Satın al" exists only on the parent's list and opens the product in the store (the normal affiliate
flow, adult mode). Adding the product to the closet from the catalog marks an open wish bought.

## 8. Friends and hearts

A friendship needs **both parents**: one creates a code on their child's profile and shares it; the other parent enters it on
their own child's profile. There is no search, no public profile, no messaging and no comment — only hearts.

| Method | Path | Body | Answer |
|---|---|---|---|
| POST | `v1/tenant/kids/{childId}/friend-code` *parent* | — | `201 { code: "DFN4-K7QX", expiresAt }` (one-time; a new code replaces the open one) |
| POST | `v1/tenant/kids/{childId}/friend` *parent* | `{ code }` | `201 { friendshipId, name, avatar, since }`; `422 friend_code_invalid`, `friend_code_own_child`, `kid_friend_limit_reached`; `409 already_friends` |
| GET | `v1/tenant/kids/{childId}/friend` | — | approved friends (name and avatar only) |
| DELETE | `v1/tenant/kids/{childId}/friend/{friendshipId}` *parent* | — | `204`, both sides and the hearts under it |
| GET | `v1/tenant/kids/{childId}/friend/{friendshipId}/shelf` | — | `{ friend, sharingEnabled, items: [{ id, category, subtype, name, brand, series, imageUrl, hearts, heartedByMe }] }` |
| PUT / DELETE | `v1/tenant/kids/{childId}/friend/{friendshipId}/item/{itemId}/heart` | — | `200` the piece; `404 kid_friend_not_found`, `not_shared` |

A friend sees only pieces marked `shared` (plush, figures, bags, hair accessories) and only while the friend's parent has
`sharingEnabled` on. A piece that stops being shared loses its hearts.

## 9. Catalog and admin

- Catalog categories `kidsClothing`, `kidsShoes`, `plush`, `figure`, `kidsBag`, `hairAccessory`, `kidsCosmetics` (panel product
  form and CSV import; optional CSV columns `series`, `ageMin`). `series` is kept for plush / figures, `ageMin` for kids
  products; **kids cosmetics require `ageMin`** (`age_min_required`). Kids products are never in the adult store (listed only
  when a kids category is asked for), the stylist, "Parçamı tamamla", palette matches, try-on or the adult wardrobe.
- Admin user detail: `children: [{ id, age, avatar, sharingEnabled, items, collection, openWishes, friends, createdAt }]` —
  counts only, no name, no photo.
- AI → Modeller lists `kid_item_recognition` (inherits Ai:FastTextModel).

## 10. Error codes

`kids_not_available` · `child_not_found` · `child_age_out_of_range` · `child_profile_limit_reached` ·
`parent_confirmation_required` · `consent_version_outdated` · `pin_required` · `pin_invalid` · `pin_incorrect` · `pin_locked` ·
`kid_item_not_found` · `kid_item_limit_reached` · `kid_cosmetic_age_mismatch` · `kid_product_not_found` ·
`kid_wish_limit_reached` · `kid_wish_not_found` · `friend_code_invalid` · `friend_code_own_child` · `already_friends` ·
`kid_friend_limit_reached` · `kid_friend_not_found` · `not_shared` · `child_mode_restricted` · `parent_only` ·
`age_min_required` · `age_min_invalid` · `series_invalid`; job failure `personInPhoto`.
