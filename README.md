# Jelly QoL

![Jelly QoL](assets/jelly-qol.png)

Quality-of-life features for **Jellyfin 12.1**, with Polish and English controls. Formerly Media Hider; title restrictions, groups and reveal schedules are preserved.

## Install or update

Requires **[File Transformation](https://github.com/IAmParadox27/jellyfin-plugin-file-transformation)** for Jellyfin 12.1 (tested with 3.0.2.0 and 3.0.3.0). Add its repository if needed:

```text
https://www.iamparadox.dev/jellyfin/plugins/manifest.json
```

Add the Jelly QoL repository in **Dashboard → Plugins → Repositories**:

```text
https://raw.githubusercontent.com/Wardf1/JellyQoL/main/manifest.json
```

Install or update, restart Jellyfin, and reload the web client. If your Jellyfin installation still uses the previous repository address, replace it with the URL above. Plugin settings are preserved. For a server still running **Media Hider 1.3**, install **1.4** from the version selector and restart before upgrading further; 1.4 handles the name transition.

File Transformation adds the scripts in memory; web-directory write permissions are unnecessary. Custom controls require the server-hosted web client. Native and separately hosted clients do not receive injected scripts.

Open **Dashboard → Plugins → Jelly QoL** in the sidebar for direct access to the settings.

## Settings tabs

### Media Hider

Administrators can search, hide and restore movies and entire series, and configure optional user groups. Visibility status appears beside the year/rating; the native three-dot menu provides hide/restore controls. Season and episode actions apply to the parent series.

Without groups, hidden titles remain administrator-only. With groups, select all non-administrator accounts or specific groups. Membership in any targeted group blocks access; administrators retain access. Deleting the final targeted group makes a title administrator-only.

Each group has an independent, optional one-time reveal date and time. Dates use the browser's time zone and are stored in UTC. **Jelly QoL → Reveal scheduled group titles** checks once a minute. Only the due group's restrictions are removed; other groups and administrator-only rules remain. The date is cleared after completion. Overdue dates are processed after startup.

Server tags and Jellyfin parental controls enforce visibility across clients. Existing unrelated tags and restrictions are preserved. Lists may need refreshing; existing playback and downloads are unaffected. **Restore all hidden titles before uninstalling.**

### Temporary guest links

Administrators can choose **Share temporarily** in a title's native three-dot menu. The popup provides an expiration date/time, a recipient-facing Jellyfin server address, a full link and a shorter `/q/` link with an optional custom name. Both links retain a random access key; no external shortening service is used. The popup lists only active links, with copy and revoke controls. Revoked or expired links are hidden, including links that expire while the popup is open. Administrators also have a separate **Active links** category in profile → Jelly QoL, listing all active shares with their titles, expiration dates, copy controls and revocation. Expiration can be set from one minute to one year ahead.

Recipients open the film, series, season or episode in the server-hosted web client without registration or manual login. Sharing a series or season includes its descendants. A hidden temporary guest account provides native playback and transcoding, with server-side checks that block other titles, accounts, administration, downloads and remote control. This is an explicit administrator grant, independent of Media Hider group restrictions. Anyone holding the link can use it until it expires or is revoked.

Expired or revoked access is rejected immediately; temporary accounts, tokens and internal tags are cleaned up automatically. Normal server shutdown disables guest sessions; valid links can be opened again after restart. **Revoke active links before disabling or uninstalling Jelly QoL.** Share records and their encryption key are stored separately in the plugin configuration directory; retain both when restoring a backup. Opening a link asks before switching an existing browser session. Guest access adds no persistent bottom banner; expiration and revocation checks continue in the background. A logout icon in the header leaves the guest session and restores the browser session saved before opening the link, when available.

### QoL

Each function can be enabled separately:

- **Active-filter warnings:** the filter icon blinks while Jellyfin's native indicator reports active filters. No extra text is added to the toolbar. Animation can be disabled; reduced-motion preferences are respected. Active filter labels and category counts update live, including collapsed categories.
- **Right-click title menu:** forwards right-clicks on media cards to the native menu. Playback actions are followed by **Remove from Continue Watching** and **Mark as watched**, when applicable. Long card menus scroll within the screen. Shift + right-click retains access to the browser menu. Inputs and players are unaffected.
- **Remove from Continue Watching:** the native card menu offers this action for partially watched movies and episodes. It clears only the signed-in account's resume position; library files, watched status, play counts and favorites are preserved. Native user query caches are refreshed so a page reload does not restore an outdated row. Polish and English home rows update immediately without reloading the page.
- **Title details:** long series, episode and original titles are centered in a bounded text block with responsive side gutters and wrap within the detail ribbon, including themes that render the info wrapper as a grid. Controls can wrap on narrow screens, and long Media Hider group labels stay within their container.
- **Search order:** Movies → Series → Discover on Seerr. Missing sections are not created, and empty result sections are hidden. Seerr results still require the integration that provides them.
- **Notification icons:** replaces supported missing icon placeholders in Jellyfin Enhanced toasts with local SVGs. Jellyfin Enhanced is optional.
- **Pagination:** adds synchronized top/bottom controls to paginated Modern library views, forwarding actions to Jellyfin's native controls.

### Services

Two configurable header shortcuts, each with its own **name and URL**. Empty addresses hide individual shortcuts. Links are hidden on login/setup pages and open in a new tab. HTTP/HTTPS addresses without embedded credentials are accepted; no personal addresses are built into the plugin.

### Announcements

An optional home-page announcement, disabled by default. Configure its title, message, bullet points, button label/URL, top/bottom position, start/end dates, automatic hide duration, appearance limit, cooldown, counter-reset period, session repeats and remembered dismissal. Dates use the browser's time zone and are stored in UTC. Zero disables an individual numeric limit as described beside each field.

Use **Test** to preview the current form values before saving. The preview works with a disabled announcement, ignores dates and limits, and does not update appearance counters or dismissal state. Only the current administrator sees it.

Counters and dismissal are separate for each account **in each browser**. A changed message starts a new announcement. Content is rendered as plain text; arbitrary HTML and scripts are unsupported. Scheduling, limits and expiry are checked while the web client is open.

QoL, Services and Announcements preferences apply server-wide and reach other open web clients within 30 seconds. Filter state comes from the active Jellyfin library view in that browser. Visibility/group settings and all settings changes require an administrator; configured service links and announcements are available only to authenticated accounts.

Requires .NET 10. Internal assembly, plugin ID, configuration file and API paths retain their original identifiers for compatibility. GPL-3.0-only. The catalog thumbnail was edited with built-in imagegen; see [its prompt](assets/jelly-qol-prompt.txt).
### Notifications

Optional server-wide notifications from **completed Seerr requests** and **new Jellyfin media**. Both sources and all media types are enabled by default in user preferences; an administrator first enables collection in the **Notifications** tab. Collection starts at activation, without sending the existing library. New accounts receive future events only.

The administrator panel provides a webhook URL, secret, ready-to-copy Seerr JSON payload, retention (1–365 days), optional Seerr-username-to-Jellyfin account mappings, diagnostics and a Test preview. In Seerr, enable **Request Available**, copy the displayed payload and set its Authorization header to the generated `Bearer …` value. The same secret may instead be sent as `X-JellyQoL-Secret`. Secrets never belong in the webhook URL. Use the Jellyfin address reachable from Seerr, including any reverse-proxy base path. See the [Seerr webhook documentation](https://docs.seerr.dev/using-seerr/notifications/webhook/).

Library notifications distinguish a genuinely new movie/episode from a replacement file. The first arrival is a generic new-media notice. Later updates announce only newly available audio languages, subtitle languages or a higher resolution (HD, Full HD, 1440p, 4K, 8K). Codec, bitrate, size, file-name and descriptive metadata changes do not create alerts; unchanged replacements and downgrades are silent. Episode identity uses the series plus season/episode number, and movie replacements use provider IDs within the same folder, with native IDs and file paths as additional matches. Unrelated content is never matched by title alone.

The plugin saves a local comparison baseline when notifications are enabled or this version first starts. Existing titles are not announced during that scan, and old technical details cannot be reconstructed retrospectively. Baselines survive restarts, personal history clearing and notification retention. Library events and matching Seerr events share one update; updates with different differences stay separate when episodes are grouped. Every displayed entry still requires access to its current Jellyfin item.

Events wait for an exact Jellyfin ID or TMDB/TVDB match. Series requests resolve to available episodes; the payload's season details restrict matching when supplied. Newly added library items settle for at least 30 seconds and wait for library scanning to finish. Episodes are grouped by series, and Seerr/library events for the same item share one notification. Availability never grants access: each feed and action rechecks native Jellyfin permissions and current Media Hider rules.

**Profile → Jelly QoL** opens account settings in a responsive popup with Appearance, Notifications and Notification history sections. Users select sources, new series/episodes/movies and “Only my Seerr requests.” Ownership uses the requesting Jellyfin user ID in the supplied payload; optional administrator mappings support other Seerr accounts. The own-request filter applies to the Seerr source only; disable library news to receive only personal requests.

A header bell shows the unread count and opens a compact notification panel in the top-right corner only when clicked. The panel has no backdrop, does not block the page and never opens automatically on entry, navigation or new events. Click outside the panel, the bell again, the close button or Escape while focused in the panel to close it. Opening marks items as shown, not read; opening a title or explicitly marking it read updates the unread count across devices. History and preferences remain available in Profile → Jelly QoL. **Clear notification history** removes retained notifications and resets the unread count only for the current account, across devices; preferences and other accounts are unaffected, and future notifications still arrive. Existing account preferences, history and read status are preserved; the old automatic-popup preference is ignored. State is persisted separately in `JellyQoL.notifications.json` in the server plugin configuration directory. History is bounded to 10,000 items and the webhook queue to 5,000 requests within the configured retention period. The notification interface requires the injected server web client.

In **Appearance**, each account can hide all library shortcuts in the header or choose individual libraries present in its current header view. This changes only navigation shortcuts, never library permissions or the home-page library tiles. Favorites defaults to a compact heart icon beside the notification bell; the account can restore the original text link. Appearance preferences follow the account across devices. The Jelly QoL profile-menu icon uses the supplied user-attributes symbol at 24 × 24 pixels.

### Media Bar

An independently implemented featured-content carousel, inspired by [Media Bar](https://github.com/IAmParadox27/jellyfin-plugin-media-bar). It appears only on the main Home tab, using accessible movies and series with backdrop artwork. Native library permissions and Media Hider rules are checked on every feed request. If another featured bar is detected, Jelly QoL suppresses its own bar rather than adding a duplicate.

The full slide list refreshes automatically every 30 seconds on Home: title, synopsis, year, ratings, genres, trailer metadata and current native Jellyfin image-cache tags for logos/backdrops. Random mode selects a fresh set every 10 minutes per account, prioritizing titles outside the previous set when available. Regular metadata refreshes do not postpone that deadline. Cached random selection stores only item IDs, so metadata and artwork updates do not require a page reload or reshuffle. Inactive slide labels/preloads refresh too, and late image callbacks cannot overwrite another slide. Series metadata includes the count of accessible seasons containing playable episodes, excluding specials (season 0), empty seasons and virtual/missing episodes; for example, **5 Sezonów** / **5 Seasons**.

**Administrator → Jelly QoL → Media Bar** controls the global on/off switch, random/recent selection, number of titles and default appearance. Appearance includes an Editor’s Choice-style full-width banner or framed card, top/center/bottom backdrop cropping, banner height, rotation interval, synopsis length, logos, ratings, genres, buttons, slide indicators, swipe distance and backdrop preloading. Material changes use a fixed 1.4-second directional crossfade with slight motion and temporary overscan, so both edges stay covered. Both scenes blend in an isolated transparent group: the incoming scene fades in while the outgoing scene reaches zero opacity, without dimming their overlap. Outgoing artwork/video stays visible until incoming artwork is ready, and rapid navigation cancels obsolete transitions. Local assets and a Shadow DOM isolate the carousel from global Jellyfin/theme rules. A narrowly scoped spacing rule reduces the gap before the next home section only while the bar is mounted; the native header and library structure are preserved. No modifications to `index.html`, global body margins or theme files are required. Reduced motion, hover/focus pause, manual navigation and keyboard controls are supported. Play opens the matching detail view and invokes its native play button only once the correct title is bound.

**Profile → Jelly QoL → Appearance** contains **Enable trailers in Media Bar** and **Start trailers with sound** for this feature. Default sound is off; when requested sound autoplay is blocked by the browser, playback falls back to muted. Appearance, trailer source (local-first/local-only/YouTube-only) and delay are global administrator settings. New accounts enable trailers by default; existing explicit opt-outs are preserved. Removed personal appearance overrides and the manual/autoplay setting.

Enabled trailers start automatically, muted, and hold slide rotation through loading, playback and buffering until the trailer ends or fails. Manual slide changes, stop, navigation, hiding the tab and logout still stop playback. Reduced motion disables automatic previews, while the trailer button remains available. Play/stop and muted/sound icons reflect current state. YouTube links come from Jellyfin metadata; no automatic search or API key is required. The existing SDK is reused, with a document-visible slotted iframe, autoplay permission and an explicit referrer policy.

Trailers occupy the right side with a curved dark/blurred boundary from 35% of the top edge to 55% of the bottom edge. At playback start, the backdrop slides left by 30% of the bar width and fades out exactly up to that boundary, by smoothly reducing only the artwork opacity above the fully opaque trailer across a broad feathered region (about 20% of bar width from 10% to 90% opacity). There is no image blur, black edge band or dark overlay; this reveal takes one second. The banner extends behind the fixed Jellyfin header while native header buttons remain above it. A single bottom opacity gradient blends into the actual page background without stacked blur/mask seams. YouTube uses hidden controls and best-effort caption suppression on readiness and API changes; burned-in captions and provider-controlled branding cannot be removed through the embed API.

Seerr webhooks do not announce movies or season episodes that have already been available for more than ten minutes. Recent native item-availability events and library-news records also count as evidence, so preserved old file dates do not hide newly imported material. Old matches are marked as skipped in administrator diagnostics. This does not delete existing notification history.
