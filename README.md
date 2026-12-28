# OneEngine

The source of two pure .NET libraries, developed together: HTML and CSS in, a DOM, styles, layout and pixels out, with no browser and no native dependencies.

| Library | NuGet packages | Read |
|---|---|---|
| OneHtml: HTML parser, DOM, CSS parser and cascade, accessibility tree and checks | `RecursiveAI.OneHtml*` | [README](README.OneHtml.md), [changelog](CHANGELOG.OneHtml.md), [third-party notices](notices/OneHtml/THIRD-PARTY-NOTICES.md) |
| OneRender: style, layout, paint, events, images and PDF | `RecursiveAI.OneRender*` | [README](README.OneRender.md), [changelog](CHANGELOG.OneRender.md), [third-party notices](notices/OneRender/THIRD-PARTY-NOTICES.md) |

Documentation for both is in [docs/](docs/index.md).

## Build and test

```sh
dotnet build -c Release OneEngine.slnx
dotnet test --no-build -c Release --solution OneEngine.slnx
```

The two libraries have their own package versions, set in `Directory.Build.props`. `dotnet pack -p:VersionSuffix=NAME` makes a prerelease of both.

## History from the earlier repositories

The history of `onehtml-csharp` and `onerender-csharp` is here, so `git log --follow` and `git blame` work on the moved files. Commits made there later are brought in with:

```sh
tools/import/import.sh onehtml <repository> <ref>
tools/import/import.sh onerender <repository> <ref>
```

It needs `git-filter-repo` and a clean checkout. It rewrites the source history to this layout in a temporary clone and merges it without committing. Changes to files this repository replaces (build settings, workflows, root files) are printed to be applied by hand.

## Licence

`MIT OR Apache-2.0`, copyright Recursive AI, LLC (`LICENSE-MIT`, `LICENSE-APACHE`). Some packages include third-party material listed in the notices above.
