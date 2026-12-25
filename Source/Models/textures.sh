#!/bin/bash
# textures.sh <folder> : draws the textures for the garden and the aquaponics unit (fbi-green.png, fbi-green-glass.png)
set -e; T=$(mktemp -d); out="$1"; c=256; cd "$T"; S() { echo "-seed $1"; }
noise() { convert -size ${c}x${c} -seed $1 plasma:gray50-gray50 -colorspace Gray -blur 0x$2 -auto-level "$3"; }
grain() { convert -size ${c}x${c} -seed $1 xc:gray50 +noise Random -colorspace Gray -blur 0x$2 -auto-level "$3"; }
tint() { convert "$1" +level-colors "$2,$3" "$4"; }
stones() { # seed count dark light out : rounded pebbles
	local i a=(); RANDOM=$1; for ((i=0;i<$2;++i)); do local x=$((RANDOM%c)) y=$((RANDOM%c)) r=$((5+RANDOM%6)) k=$((RANDOM%100)); for dx in 0 $c -$c; do for dy in 0 $c -$c; do local X=$((x+dx)) Y=$((y+dy)); [ $X -gt -14 ] && [ $X -lt $((c+14)) ] && [ $Y -gt -14 ] && [ $Y -lt $((c+14)) ] && a+=(-fill "gray($((14+k/8))%)" -draw "ellipse $((X+1)),$((Y+2)) $((r+1)),$((r*4/5+1)) 0,360" -fill "gray($((38+k/3))%)" -draw "ellipse $X,$Y $r,$((r*4/5)) 0,360" -fill "gray($((55+k/3))%)" -draw "ellipse $((X-1)),$((Y-2)) $((r*3/5)),$((r*2/5)) 0,360"); done; done; done
	convert -size ${c}x${c} xc:gray10 "${a[@]}" -blur 0x0.7 g.png; tint g.png "$3" "$4" "$5"; }
# wood: three planks with grain
convert -size ${c}x${c} -seed 3 xc:gray50 +noise Random -colorspace Gray -motion-blur 0x26+0 -auto-level w.png; tint w.png "#5d3c20" "#a87a48" wood0.png
convert wood0.png -fill "#2a1a0e" -draw "rectangle 0,83 $c,86" -draw "rectangle 0,169 $c,172" -draw "rectangle 0,0 $c,1" -fill "#ffffff18" -draw "rectangle 0,87 $c,88" -draw "rectangle 0,173 $c,174" -fill "#3b2715" -draw "circle 12,42 14,42 circle 12,128 14,128 circle 12,214 14,214 circle 244,42 246,42 circle 244,128 246,128 circle 244,214 246,214" wood.png
grain 5 1.1 a.png; noise 6 3 b.png; convert a.png b.png -average s.png; tint s.png "#1d120a" "#5e4027" soil.png
stones 11 900 "#23262a" "#b9b2a2" gravel.png
stones 12 700 "#2a120a" "#c98760" clay.png
grain 8 0.6 m.png; tint m.png "#2b2e31" "#393d41" metal.png; tint m.png "#c6c8c6" "#dcdedb" white.png; tint m.png "#8b9094" "#a2a7aa" pipe.png
convert -size ${c}x${c} gradient:"#2f8fa8"-"#0d3346" -attenuate .1 +noise Gaussian -blur 0x1 blue.png
convert -size ${c}x${c} xc:"#fff4ff" lamp.png
# a small control panel: a screen with two bars and three lights
convert -size ${c}x${c} xc:"#23272b" -fill "#0a1512" -draw "roundrectangle 20,40 150,216 8,8" -fill "#4fe07a" -draw "rectangle 36,120 58,200 rectangle 70,90 92,200" -fill "#f2b84a" -draw "rectangle 104,150 126,200" -fill "#58e58a" -draw "circle 190,70 200,70" -fill "#58e58a" -draw "circle 190,128 200,128" -fill "#6fc7ff" -draw "circle 190,186 200,186" panel.png
convert -size ${c}x${c} xc:"#6d706f" stone0.png; grain 21 2 st.png; tint st.png "#4b4d4c" "#8e918c" rock.png
convert -size ${c}x${c} xc:"#101214" rubber.png; # for the closed cabinets: walls in the glow of plant lights, a blue handrail, a white bag, a label
convert -size ${c}x${c} gradient:"#ffd9fb"-"#a85fb4" -attenuate .05 +noise Gaussian -blur 0x1 grow.png; tint m.png "#2458ad" "#3a72c9" rail.png
grain 31 1.4 bg.png; tint bg.png "#cfcdc4" "#efeee8" bag0.png; convert bag0.png -fill none -stroke "#9a988f" -strokewidth 3 -draw "line 0,22 $c,22 line 0,234 $c,234" -strokewidth 2 -draw "line 128,40 128,216" bag.png
convert -size ${c}x${c} xc:"#f1f1ec" -fill "#e8a32a" -draw "rectangle 0,0 $c,52" -fill "#1d2023" -draw "rectangle 26,86 230,100 rectangle 26,118 200,132 rectangle 26,150 214,164" -fill "#2d6cc4" -draw "roundrectangle 26,188 230,228 8,8" label.png
montage wood.png soil.png gravel.png clay.png metal.png white.png pipe.png blue.png lamp.png panel.png rock.png rubber.png grow.png rail.png bag.png label.png -tile 4x4 -geometry ${c}x${c}+0+0 -background white png24:"$out/fbi-green.png"
# left half: glass, right half: water
convert -size 64x64 xc:"#bfe6ea24" g1.png; convert -size 64x64 xc:"#3fa6b873" g2.png; convert g1.png g2.png +append png32:"$out/fbi-green-glass.png"; rm -rf "$T"
