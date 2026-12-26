#!/usr/bin/env bash
# Runs CM's existing unit tests (NUnit) on Linux. The test sources are compiled in place from the repository root;
# the project files here only add .NET 10 and the Linux libraries.
#
# Left out (see each .csproj): WPF-only tests (EmojiTest, AcEnabledOnlyCollectionTest), WinForms charts (LutTest),
# downloads from file-hosting sites (FlexibleLoaderTest), and ProcessExtensionTest (it starts Windows' notepad
# elevated). Known failures, not Linux bugs: tests that read the author's own files (D:\Games\…, AI lines of
# tracks that aren't installed, test data missing from the repository), FileUtils path tests that expect `\`
# (Linux paths use `/` by design), SimpleSerializationTest.BoolTest (expects a month-first locale), and
# DataWrapperTest (asks for rules.txt, the file is Rules.txt; works on Windows because names ignore case there).
set -u
cd "$(dirname "$0")/.."
status=0
for project in StringBasedFilter.Tests FirstFloor.ModernUI.Tests AcManager.Tools.Tests AcTools.Tests; do
    echo "== $project"
    dotnet test "tests/$project" --filter "FullyQualifiedName!~ProcessExtensionTest" --nologo -v quiet "$@" || status=1
done
exit $status
