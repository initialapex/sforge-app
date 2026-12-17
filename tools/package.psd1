# What ships in the release zip (New-ReleasePackage.ps1). Build-ReleasePackage.ps1 publishes into
# artifacts\publish\win-x64 first and adds -win-x64 to the zip name.
@{
    Name  = 'sforge-app'
    Files = @(
        # The self-contained publish folder, at the top of the zip: sforge-app.exe, the runtime,
        # WebView2Loader.dll, and the pages in web\.
        @{ From = 'artifacts\publish\win-x64'; To = '' }
    )
}
