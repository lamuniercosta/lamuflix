#!/usr/bin/env bash
# DEV-575 AC13 fixtures (brief Q10 / CONCLUSIONS Q10): 30 s MKVs with Cues,
# 2 s keyframes (15 cues over >=20 s), synthetic test source and tone.
# Regenerate from the repository root with:
#   bash tests/LamuFlix.IntegrationTests/Fixtures/DEV575/generate-fixtures.sh
# Requires ffmpeg on PATH. Do not rewrite the committed fixtures in tests.
set -euo pipefail

output_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

ffmpeg -y -hide_banner -loglevel error \
  -f lavfi -i 'testsrc2=size=320x180:rate=25:duration=30' \
  -f lavfi -i 'sine=frequency=440:sample_rate=48000:duration=30' \
  -map 0:v:0 -map 1:a:0 \
  -c:v libx264 -preset veryfast -pix_fmt yuv420p -profile:v main \
  -b:v 120k -maxrate 160k -bufsize 320k \
  -g 50 -keyint_min 50 -sc_threshold 0 \
  -c:a ac3 -b:a 96k -ac 2 \
  -f matroska "${output_dir}/ac3-cues-30s.mkv"

ffmpeg -y -hide_banner -loglevel error \
  -f lavfi -i 'testsrc2=size=320x180:rate=25:duration=30' \
  -f lavfi -i 'sine=frequency=440:sample_rate=48000:duration=30' \
  -map 0:v:0 -map 1:a:0 \
  -c:v libx264 -preset veryfast -pix_fmt yuv420p -profile:v main \
  -b:v 120k -maxrate 160k -bufsize 320k \
  -g 50 -keyint_min 50 -sc_threshold 0 \
  -c:a aac -b:a 96k -ac 2 \
  -f matroska "${output_dir}/aac-cues-30s.mkv"

ffmpeg -y -hide_banner -loglevel error \
  -f lavfi -i 'testsrc2=size=320x180:rate=24000/1001:duration=40' \
  -f lavfi -i 'sine=frequency=440:sample_rate=48000:duration=40' \
  -map 0:v:0 -map 1:a:0 \
  -c:v libx264 -preset veryfast -pix_fmt yuv420p \
  -bf 2 -g 1000 -sc_threshold 0 \
  -force_key_frames 3,4,5,12,14,15,16,17,17.1,24,25,33 \
  -b:v 120k -maxrate 160k -bufsize 320k \
  -c:a ac3 -b:a 96k -ac 2 \
  -f matroska "${output_dir}/ac3-bframes-uneven-40s.mkv"

echo "generated ${output_dir}/ac3-cues-30s.mkv, ${output_dir}/aac-cues-30s.mkv and ${output_dir}/ac3-bframes-uneven-40s.mkv"
