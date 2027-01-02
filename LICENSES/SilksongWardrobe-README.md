<p align="center">
    <img src="https://github.com/Zmarfan/SilksongWardrobe/blob/master/Readme/readme-banner.png">
</p>

# SilksongWardrobe

SilksongWardrobe is a mod for [Hollow Knight Silksong](https://hollowknightsilksong.com/) which allows the player to change the color of Hornet's dress. 
In addition to this, it also provides a non-technical solution for using custom skins/dress patterns for Hornet.
All relevant textures needed for custom alterations are provided with the mod as .png files making it easy to create an experience tailored just for you.
It is basically like how minecraft texturepacks work!

All pre-rendered cutscenes will however still show default red Hornet.

<mark>The dresses in the above image with dots/stripes are examples of custom skins that *can* be made but are not part of this mod as is.</mark>

---

## Configuration

To configure which color you want Hornet's dress to be or if a different set of textures should be used you can modify the configuration file stored in `...\Hollow Knight Silksong\BepInEx\config` called **org.lordzmarfan.plugins.silksongwardrobe**.

- You may toggle the mod on and off using a boolean (true/false) by editing the **Enabled** property.
- You may change the base color the mod considers the dress to be by editing the **BaseColor** property. Only change this if the set of textures you are using have a different base color than that of the original game.
- You may specify which color Hornet's dress should be by editing the **Color** property.
- You may also specify which directory of textures that should be used by editing the **AssetsFolderName** property.

## Installation

1. Download [Bepinex](https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.3/BepInEx_win_x64_5.4.23.3.zip)
2. Extract the contents of that zip into your game directory (default: `C:\Program Files (x86)\Steam\steamapps\common\Hollow Knight Silksong`)
3. If this is the first time adding Bepinex you will need to start the game and close it again to generate all relevant configuration files.
4. Download the latest release of SilksongWardrobe
5. Navigate to `...\Hollow Knight Silksong\BepInEx\plugins` and extract the folder called **SilksongWardrobe** which should contain a folder called assets and a .dll file.
6. Start the game and close it again to generate a configuration file called **org.lordzmarfan.plugins.silksongwardrobe** in `...\Hollow Knight Silksong\BepInEx\config`
7. Modify this configuration file to specify which color Hornet's dress should be or if a different set of textures should be used.
8. Enjoy your experience playing Hollow Knight Silksong in any dress you want!

## Misc

If you experience any issues with this mod you are more than welcome to let me know and I will try to fix it.

Due to loading and combining .png from disk this mod will take a few more extra seconds when first starting the game. 

Do **not** complain to the developers of Hollow Knight Silksong while using mods. If you experience any issues make sure to completely remove all mods to verify that the mods are not the issue before making any bug reports.
