# Release packaging

From the repository root, use `./eng/package-release.ps1 -LocalTestIdentity` for local
validation. It publishes the self-contained Windows x64 app with `CinderLicensedRelease=true`,
builds the Inno Setup EXE and creates an unsigned MSIX using the Windows SDK MakePri and
MakeAppx. The package includes the Rust DLL, Spanish resources, the bundled fonts and notices.
Artifacts and SHA-256 checksums are generated under `artifacts/release/`.

Ordinary solution builds intentionally run as development builds with licensing disabled.
The distributed build uses the EASystems HTTPS API and its embedded Ed25519 public key,
with enforcement active at startup and periodic renewal while running. The server must
be updated with Cinder support before distribution.

For Store packaging, pass `-IdentityName`, `-Publisher` and `-PublisherDisplayName` as
registered in Partner Center under Product management > Product identity. The local
validation identity is only for checking the manifest and package. Store publication,
signing, installation on a clean Windows machine and the final registered identity remain
unverified. The installed Inno Setup compiler identifies itself as noncommercial-use-only;
the local installer is a validation build. Use an appropriately licensed compiler when
building for commercial distribution.

The separate EASystems website repository contains the Cinder listing and product-aware
backend. Publish the backend migration before distributing the app, and register the
published installer with the Cinder product in the existing releases API. The website
will display the actual availability obtained from that API.
