#!/usr/bin/env bash
# What an open editor rewrites by itself, put back (never the files of this work).
cd "$(dirname "$0")/../../../.."; git checkout -q -- ProjectSettings Assets/AddressableAssetsData Assets/Settings Assets/Plugins/FMOD Assets/Resources/DOTweenSettings.asset "Assets/TextMesh Pro" Assets/UI/Fonts
git status --short | grep -v '^??'
