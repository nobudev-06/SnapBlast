# How to apply (one overlay, everything included)

1. Extract this zip INTO THE MAUI APP PROJECT FOLDER (the one with MauiProgram.cs and MainPage.xaml). Overwrite when asked.
   Do not extract into the test project.
2. Not included because I never saw the files: Views/LoginPage.xaml. Add this under your Sign in button:
       <Button Text="Continue offline" Command="{Binding ContinueOfflineCommand}" IsEnabled="{Binding IsNotBusy}" />
3. _optional-tests/BlastEngineTests.cs goes in the TEST project (not the app). It needs the linked files described in the chat.
   The app project must not compile the Tests folder: add to the app .csproj
       <ItemGroup><Compile Remove="Tests\**" /></ItemGroup>
   and make sure the app .csproj has no xunit / Microsoft.NET.Test.Sdk references.
4. Delete bin and obj in the app project, then rebuild.
