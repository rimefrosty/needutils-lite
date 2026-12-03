Client mods bundled into Need Utils Lite
=========================================

Everything in this folder is embedded into NeedUtilsLite.exe at build time (see NeedUtilsLite.csproj),
and installed from the "Client mods" page.

Put these 3 files here before building (copy them from your NEEDRO folder or the source folders):

    NeedHud.asi
    NeedMapOverlay.asi
    NeedCmd.asi

Already here (default settings, only written when the player has no settings file yet):

    NeedHud.ini
    NeedMapOverlay.ini

Sources:
  NeedHud:          Documents\Claude Projects\NEEDRO HUD ASI\hud\src2
  NeedMapOverlay:   freebuff workspace, hud\mapoverlay\NeedMapOverlay.cpp
  NeedCmd:          Mods\src\NeedCmd

Adding another add-on later:
  1. Copy its .asi (and default .ini) into this folder.
  2. Add an entry to ClientMods.All in Core\ClientMods.cs (title, what it does, how to use it, file names).
  3. Add its settings to ModSettings.cs if the settings window should edit it.

If an .asi is missing at build time the page shows "Not included in this build" for that add-on.
