# Compiles everything in memory, as the app does, and runs the tests.
#Requires -PSEdition Desktop
$ErrorActionPreference = 'Stop'
$files = @(Get-ChildItem "$PSScriptRoot\src\*.cs" | ForEach-Object { $_.FullName }) + "$PSScriptRoot\tests\Tests.cs"
Add-Type -Path $files -ReferencedAssemblies @(
    'System.Core', 'System.Net.Http', 'System.Web.Extensions', 'System.Xaml', 'System.Drawing', 'System.Windows.Forms',
    'WindowsBase', 'PresentationCore', 'PresentationFramework', 'UIAutomationClient', 'UIAutomationTypes')
exit [TaskbarUsage.Tests]::Main()
