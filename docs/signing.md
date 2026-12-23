# Signing releases

How a signed ScreenMoon release is made, and what has to be set up once. The policy itself is in the [README](../README.md#code-signing-policy).

## Set up once (after SignPath Foundation has accepted the project)

1. In SignPath, add the trusted build system *GitHub.com* to the project **ScreenMoon** and use this repository's address.
2. Paste this artifact configuration. It only accepts a file whose product name and version are right:

   ```xml
   <?xml version="1.0" encoding="utf-8"?>
   <artifact-configuration xmlns="http://signpath.io/artifact-configuration/v1">
     <zip-file>
       <pe-file path="ScreenMoon.exe" product-name="ScreenMoon">
         <authenticode-sign description="ScreenMoon" description-url="https://github.com/Mexipepzi/ScreenMoon" />
       </pe-file>
     </zip-file>
   </artifact-configuration>
   ```

3. In GitHub under Settings > Secrets and variables > Actions, create the secret `SIGNPATH_API_TOKEN` and the variable `SIGNPATH_ORGANIZATION_ID`.
4. Check that the project slug (`ScreenMoon`) and the policy slug (`release-signing`) in [build.yml](../.github/workflows/build.yml) match the ones in SignPath.

## Every release

1. Raise `Version` in [ScreenMoon.csproj](../src/ScreenMoon.csproj) and write [release-notes.md](release-notes.md).
2. Actions > Build > Run workflow, tick *Prepare a release*.
3. Approve the signing request in SignPath (skipped until signing is set up).
4. Check the draft under Releases and publish it. Both files must stay attached under their names: `ScreenMoon-Setup.exe` is loaded by the app, `ScreenMoon-Setup.zip` by the script versions 1.2.0 to 1.3.0.
