# Developer notes

## Windows icon

The WPF window and the Windows executable use the same checked-in ICO. The adjacent SVG files are editable masters. Use the simplified master for sizes through 24 px.

Keep both 16 px and 32 px frames. A successful build does not prove that an icon is embedded in the shipped executable. Inspect the PE icon resources from the published executable and compare them to the ICO.

The Setup manifest points to the same ICO. Check the built Setup, the outer PortableApps installer and the root portable launcher separately before release.

The published 0.1.3 outer PAF used a different icon from its launcher and menu. The wizard reads its own icon slot under App/installer; fill it on the private extracted copy. Do not use the compiler if its download fails the pinned SHA-256 check. Verify the outer EXE as data after a full build.
