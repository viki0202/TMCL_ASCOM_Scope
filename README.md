# vkTMCLScope

ASCOM telescope driver and test application for a TMCL-controlled mount.

## Requirements

- Windows
- Visual Studio with the .NET Framework 4.0 developer tools
- ASCOM Platform 6.x installed
- A compatible TMCL controller and serial connection for hardware testing

The driver targets .NET Framework 4.0 and uses the ASCOM assemblies installed on
the local machine. The test application is in `vkTMCLScopeTestForms`.

## Build

Open `vkTMCLScopeDrv.sln` in Visual Studio and build the required platform
(`Any CPU` or `x86`). The legacy command-line build can also be started with
`build_sln.bat`, provided the referenced .NET Framework MSBuild paths exist on
the machine.

Hardware is not required to compile the solution, but it is required to verify
serial communication and mount movement.

## Signing key

The driver project currently references `ASCOMDriverTemplate.snk`. Before making
the repository public, confirm that this is only a disposable/template key. If
it is used for released assemblies, keep it private, replace it with a new key,
and remove the old key from Git history before publishing.

## Repository contents

- `vkTMCLScopeDrv` - ASCOM telescope driver
- `vkTMCLScopeTestForms` - Windows Forms test application
- `vkTMCLScopeDrv.sln` - Visual Studio solution

Build output under `bin/` and `obj/` is intentionally excluded from Git.

## License

No license has been selected for this repository yet. Add a `LICENSE` file
before accepting contributions or distributing the code.