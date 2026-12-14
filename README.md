# Emby IGDB

IGDB game metadata and artwork provider for Emby Server, based on the architecture and CI/CD approach of [Astrotomic/emby-plugin-wikidata](https://github.com/Astrotomic/emby-plugin-wikidata). Uses the official IGDB v4 API and Twitch OAuth2 client credentials.

## Features

- Registers an IGDB external identifier and website link for Game items. Numeric ID links may show an IGDB suggested-game page requiring one additional click.
- Offers IGDB search results in Emby's Identify dialog.
- Downloads game titles, English descriptions, first release dates and genres.
- Downloads cover images and backdrop artwork/screenshots.
- Automatically matches a game only on an unambiguous exact title, optionally disambiguated by release year. Explicit IGDB IDs always take priority. Ambiguous names are left untouched.
- Does not rename, move, remove or deduplicate game files.

## Setup

1. Register an application at the [Twitch developer console](https://dev.twitch.tv/console/apps) and obtain its Client ID and Client Secret. IGDB uses Twitch's server-to-server OAuth Client Credentials flow. For registration, use a unique name such as Emby IGDB, your Emby HTTPS URL as the OAuth redirect URL, Application Integration as the category, and Confidential as the client type. Click Add for the redirect URL. No redirect URL is actually used by this plugin. The plugin settings page also includes these instructions.
2. Download Emby.IGDB.dll from the [latest GitHub release](https://github.com/Astrotomic/emby-plugin-igdb/releases/latest), copy it into Emby's plugins directory, and restart Emby.
3. Open Plugins > IGDB > Settings and save the Client ID and Client Secret. The secret is stored in the Emby plugin configuration, not in GitHub or GitHub Actions. A blank secret field keeps the existing value.
4. Open your Games library settings. Enable IGDB for metadata and images (if those options are available for your Emby version and library type), and select its priority relative to NFO.
5. Test Identify on one game, then refresh missing metadata/artwork on one game before doing any library-wide refresh. Existing NFO metadata is subject to Emby's refresh/merge settings; back it up before choosing replace all.

GameBrowser or another plugin must create/recognize Emby Game items. IGDB provides metadata, not ROM emulation or game-file detection.

## Build and CI/CD

Run: dotnet build Emby.IGDB.csproj -c Release

The project targets netstandard2.0 and uses the same Emby SDK package baseline as the Wikidata plugin (MediaBrowser.Server.Core 4.10.0.24-beta2). Branches and pull requests get a build check. A successful build on main creates a GitHub release tagged v<Version> with the DLL. Bump Version in Emby.IGDB.csproj for each release; already-existing tags are not overwritten.

## Matching and limitations

- IGDB offers general game metadata, not ROM checksum identification. Platform-specific releases with identical titles may require manual selection with Identify.
- The current plugin does not use a platform-specific match signal because the Emby Game lookup does not consistently provide one. It deliberately refuses ambiguous automatic matches.
- This initial version pulls IGDB's English text. IGDB does not provide localized summaries through the basic games endpoint.
- If credentials are missing, automatic results and searches are empty. OAuth/API errors surface in Emby server logs; inspect those before retrying a complete library refresh.
- Searches are serialized and rate-limited; a single short retry is made for 429 responses. The access token is cached until shortly before expiry.
- Existing provider metadata and NFO files are not modified directly. Emby decides when/how to persist fields and images.

## API references

- [IGDB API](https://api-docs.igdb.com/)
- [Twitch Client Credentials](https://dev.twitch.tv/docs/authentication/getting-tokens-oauth/)
- [Emby plugin documentation](https://dev.emby.media/)

## Extended metadata (0.2.0)

Community ratings are converted from IGDB's 0–100 scale to Emby's 0–10 scale; critic ratings remain 0–100. Developers and publishers populate Studios. Themes, keywords, modes, perspectives, collections and franchises populate deduplicated Tags (collections and franchises restored in 0.2.2). Alternative names participate in exact matching. Age ratings use the library's country-specific board where an unambiguous rating exists. Since 0.2.1, collections and franchises are supplied as native Emby imported collection metadata, with separate IGDBCollection and IGDBFranchise identifiers. Emby controls collection creation, membership and minimum size. Existing manual collections are not directly modified by the plugin. Refresh existing game metadata to import collection links; a full metadata refresh may be required to restore collection and franchise tags. Runtime support for automatic collection creation on Game items depends on Emby. Descriptions and artwork remain IGDB defaults; localized text and image selection are not implemented.

In 0.2.2, collection and franchise names are also imported as tags because native collections are not displayed in tested Emby game libraries. Native imported collection metadata is retained for compatibility. Tags can support Emby's similar-item recommendations; ranking is controlled by Emby.

## Age rating fallback (0.2.3)

Prefer the library country's rating board, then PEGI, ESRB, USK, CERO, ACB, GRAC and other available boards in alphabetical order. Skip boards with conflicting ratings. Preserve the original rating board and category; no unofficial equivalence conversion is performed. Foreign ratings may not be recognized by Emby's parental controls.
