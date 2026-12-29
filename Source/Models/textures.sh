#!/bin/bash
# textures.sh <folder> : draws the textures for the garden and the aquaponics unit (fbi-green.png, fbi-green-glass.png) and for the workshop (fbi-shop.png)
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
convert -size 64x64 xc:"#bfe6ea24" g1.png; convert -size 64x64 xc:"#3fa6b873" g2.png; convert g1.png g2.png +append png32:"$out/fbi-green-glass.png"
# the workshop: brushed steel, red paint, a board with holes, and a drawing of a rocket that's twice as big as the rest
convert -size ${c}x${c} -seed 41 xc:gray50 +noise Random -colorspace Gray -motion-blur 0x18+0 -auto-level bs.png; tint bs.png "#7d8286" "#aeb3b6" steel.png
grain 42 0.8 rp.png; tint rp.png "#a32a20" "#b8372b" red.png; tint m.png "#c9cac4" "#dbdcd6" peg0.png
a=(); for i in 0 1 2 3 4 5 6 7; do for j in 0 1 2 3 4 5 6 7; do x=$((20+i*3072/100)) y=$((20+j*3072/100)); a+=(-fill "#f4f4ef" -draw "circle $x,$((y+2)) $((x+5)),$((y+2))" -fill "#2a2c2e" -draw "circle $x,$y $((x+5)),$y"); done; done; convert peg0.png "${a[@]}" peg.png
a=(); for x in 10 133 256 379; do a+=(-draw "polygon $x,0 $((x+61)),0 $((x+61-256)),256 $((x-256)),256"); done; convert -size ${c}x${c} xc:"#e9b21f" -fill "#1b1c1e" "${a[@]}" hazard.png
w=(-fill none -stroke "#dcecff" -strokewidth 3); th=(-strokewidth 1 -stroke "#a9cdf5")
a=(); for ((x=0;x<=512;x+=32)); do a+=(-draw "line $x,0 $x,512" -draw "line 0,$x 512,$x"); done
convert -size 512x512 xc:"#1b4f93" -fill none -stroke "#3a6cae" -strokewidth 1 "${a[@]}" "${w[@]}" -draw "rectangle 14,14 497,497" \
	-draw "path 'M 160,132 C 164,90 182,60 200,44 C 218,60 236,90 240,132 Z'" -draw "rectangle 160,132 240,236" -draw "rectangle 160,236 240,346" -draw "line 160,250 240,250" -draw "path 'M 172,346 L 228,346 L 222,362 C 232,382 240,398 244,416 L 156,416 C 160,398 168,382 178,362 Z'" \
	-draw "path 'M 160,286 L 118,352 L 118,392 L 160,346'" -draw "path 'M 240,286 L 282,352 L 282,392 L 240,346'" -draw "circle 200,104 211,104" "${th[@]}" -draw "line 200,30 200,440" -draw "line 170,150 170,226" -draw "line 230,150 230,226" -draw "line 170,262 170,336" -draw "line 230,262 230,336" \
	-draw "line 90,44 90,416" -draw "line 82,44 150,44" -draw "line 82,416 150,416" -draw "line 118,452 282,452" -draw "line 118,400 118,460" -draw "line 282,400 282,460" -draw "path 'M 90,44 l -5,14 l 10,0 Z'" -draw "path 'M 90,416 l -5,-14 l 10,0 Z'" -draw "path 'M 118,452 l 14,-5 l 0,10 Z'" -draw "path 'M 282,452 l -14,-5 l 0,10 Z'" \
	-strokewidth 3 -stroke "#dcecff" -draw "circle 400,120 440,120" -draw "circle 400,120 420,120" -draw "path 'M 372,226 L 428,226 L 420,244 C 436,268 448,292 454,318 L 346,318 C 352,292 364,268 380,244 Z'" "${th[@]}" -draw "line 344,120 456,120" -draw "line 400,64 400,176" -draw "line 400,214 400,330" -draw "line 244,372 330,300" \
	-strokewidth 2 -stroke "#dcecff" -draw "rectangle 326,402 497,497" -draw "line 326,434 497,434" -draw "line 326,466 497,466" -draw "line 412,434 412,497" -strokewidth 5 -draw "line 340,418 450,418" -strokewidth 3 -draw "line 338,450 396,450" -draw "line 338,482 380,482" -draw "line 424,450 480,450" -draw "line 424,482 462,482" print.png
convert -size 1024x1024 xc:black steel.png -geometry +0+0 -composite red.png -geometry +256+0 -composite peg.png -geometry +512+0 -composite wood.png -geometry +768+0 -composite metal.png -geometry +0+256 -composite white.png -geometry +256+256 -composite pipe.png -geometry +512+256 -composite rail.png -geometry +768+256 -composite \
	rubber.png -geometry +0+512 -composite hazard.png -geometry +256+512 -composite print.png -geometry +512+512 -composite panel.png -geometry +0+768 -composite lamp.png -geometry +256+768 -composite png24:"$out/fbi-shop.png"; rm -rf "$T"
# the flexible tunnel: once around it from left to right, one fold from top to bottom. Soft grey cloth, darker down in the folds, with two orange straps and two strips of light
convert -size 1024x128 -seed 51 xc:gray50 +noise Random -colorspace Gray -blur 0x0.9 -auto-level +level-colors "#a5a7a3,#bcbdb8" cloth.png
convert -size 1024x64 gradient:"#ffffff"-"#5c5f60" half.png; convert half.png -flip up.png; convert up.png half.png -append fold.png
a=(); for x in 0 128 256 384 512 640 768 896; do a+=(-fill "#8d908d" -draw "rectangle $x,0 $((x+1)),127"); done
convert cloth.png "${a[@]}" -fill "#d9822b" -draw "rectangle 186,0 198,127 rectangle 698,0 710,127" -fill "#e8e6dc" -draw "rectangle 443,0 451,127 rectangle 955,0 963,127" fold.png -compose Multiply -composite png24:"$out/fbi-tube.png"
convert -size 1024x128 xc:black -fill "#e9dcbc" -draw "rectangle 443,0 451,127 rectangle 955,0 963,127" fold.png -compose Multiply -composite png24:"$out/fbi-tube-glow.png"
