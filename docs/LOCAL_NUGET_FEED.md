# Install LogixTagRelay from a local NuGet feed

A local NuGet feed is a folder of `.nupkg` files. Visual Studio can browse it and install packages into your project. The interface ZIP ships your compiled contract and its source files. Keep the reusable NuGet packages in a separate feed. [Microsoft Learn on local feeds](https://learn.microsoft.com/en-us/nuget/hosting-packages/local-feeds)

## 1. Choose a feed folder

Extract the **local NuGet feed** ZIP from the [GitHub release](https://github.com/votecoffee/LogixTagRelay/releases/tag/v0.8.2-preview.1). Point Visual Studio to the extracted folder, the demo's `packages` folder, or `artifacts/packages` after building from source. **Install Local NuGet Feed.cmd** optionally copies the available `.nupkg` files into `%LOCALAPPDATA%\LogixTagRelay\NuGetFeed` and prints the path to register. The command is included in the feed ZIP and is also available in `scripts/`.

With the command next to the `.nupkg` files, double-click it. From the repository root, you can also point it to the demo packages or choose a different feed folder.

```powershell
& '.\scripts\Install Local NuGet Feed.cmd' -PackageDirectory "$env:USERPROFILE\Downloads\LogixTagRelay-Demo\packages"
```

To choose your own feed location, add `-FeedPath 'C:\NuGet\LogixTagRelay'`. Existing identical packages are kept. If a feed already contains different bytes for the same package filename, use a separate feed for that build or a new package version.

## 2. Register the source in Visual Studio

1. Open **Tools → Options → NuGet Package Manager → Package Sources**. You can also open these settings from the gear next to **Package source** in the NuGet window.
2. Add a source named `LogixTagRelay Local` and set its path to the feed folder from step 1. Save the settings.
3. Keep nuget.org or your organization's approved dependency feed enabled for third-party dependencies. If your solution uses package source mapping, map `LogixTagRelay` and `LogixTagRelay.*` to the local source.

For several developers, a shared folder can serve as the source. Register its path on each PC or use your solution's NuGet configuration. [Visual Studio package sources](https://learn.microsoft.com/en-us/nuget/consume-packages/install-use-packages-visual-studio#package-sources) · [Package source mapping](https://learn.microsoft.com/en-us/nuget/consume-packages/package-source-mapping)

## 3. Install packages into your project

1. In Solution Explorer, right-click the consuming project and choose **Manage NuGet Packages**.
2. Select `LogixTagRelay Local` as **Package source**, open **Browse**, and check **Include prerelease**.
3. Install `LogixTagRelay` and any transport packages you use. Match the version listed in the contract ZIP's `README.txt`. For the current preview, that version is `0.8.2-preview.1`.
4. Add the compiled contract DLL to the project using the [consumer manual](CONSUMER_MANUAL.md).

Visual Studio restores these packages into its package cache as it builds your project. The local feed remains the source for future restores. [Install packages in Visual Studio](https://learn.microsoft.com/en-us/nuget/consume-packages/install-use-packages-visual-studio#find-and-install-a-package)
