#!/bin/bash
# textures.sh <folder> : draws the textures of the flexible tunnel (fbi-tube.png, fbi-tube-glow.png)
set -e; T=$(mktemp -d); out="$1"; cd "$T"
# the flexible tunnel: once around it from left to right, one fold from top to bottom. Soft grey cloth, darker down in the folds, with two orange straps and two strips of light
convert -size 1024x128 -seed 51 xc:gray50 +noise Random -colorspace Gray -blur 0x0.9 -auto-level +level-colors "#a5a7a3,#bcbdb8" cloth.png
convert -size 1024x64 gradient:"#ffffff"-"#5c5f60" half.png; convert half.png -flip up.png; convert up.png half.png -append fold.png
a=(); for x in 0 128 256 384 512 640 768 896; do a+=(-fill "#8d908d" -draw "rectangle $x,0 $((x+1)),127"); done
convert cloth.png "${a[@]}" -fill "#d9822b" -draw "rectangle 186,0 198,127 rectangle 698,0 710,127" -fill "#e8e6dc" -draw "rectangle 443,0 451,127 rectangle 955,0 963,127" fold.png -compose Multiply -composite png24:"$out/fbi-tube.png"
convert -size 1024x128 xc:black -fill "#e9dcbc" -draw "rectangle 443,0 451,127 rectangle 955,0 963,127" fold.png -compose Multiply -composite png24:"$out/fbi-tube-glow.png"
rm -rf "$T"
