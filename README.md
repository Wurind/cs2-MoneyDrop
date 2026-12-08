<p align="center">
  <img width="600" alt="MoneyDrop" src="https://github.com/user-attachments/assets/c92847ac-a83e-402c-b6f0-4223c8a24e36">
</p>

<h1 align="center">CounterStrikeSharp - CS2 MoneyDrop Plugin</h1>

<p align="center">
  Players can drop and collect money like weapons on death and while alive.
</p>

<p align="center">
  <img src="https://img.shields.io/github/v/release/Wurind/cs-MoneyDrop?style=flat-square&color=red">
  <img src="https://img.shields.io/badge/CounterStrikeSharp-1.0.381-blue?style=flat-square">
  <img src="https://img.shields.io/github/downloads/Wurind/cs-MoneyDrop/total?style=flat-square">
  <img src="https://img.shields.io/github/stars/Wurind/cs-MoneyDrop?style=flat-square">
  <img src="https://img.shields.io/github/license/Wurind/cs-MoneyDrop?style=flat-square">
</p>

<p align="center">
  <a href="https://github.com/Wurind/cs-MoneyDrop/releases/latest">
    <img src="https://img.shields.io/badge/Download-Latest%20Release-red?style=for-the-badge">
  </a>
</p>

## Compatibility

Currently supports Linux servers only.

## Features

- Players drop 50% of their current balance on death, split into piles of up to $1,000
- Press G while holding a knife to drop $1,000 or the remaining balance if lower
- Collect money by walking over it, up to a $16,000 balance

## Optional pickup sound

To enable the money pickup sound:

1. Add `moneypickup.vsnd_c` to your CS2 addon under `sounds/moneypickup.vsnd_c`.
2. Set `EnablePickupSound` to `true` in the generated plugin configuration.
3. Restart the server or change the map.

## Credits

Inspired by [Players Drop Money](https://forums.alliedmods.net/showthread.php?p=600758) for CS 1.6. Credit to shine771 for the original plugin.

## Developer

Developed by [Wurind](https://github.com/Wurind). AI was used to develop this plugin. If you find this plugin useful, consider leaving a star! :)
