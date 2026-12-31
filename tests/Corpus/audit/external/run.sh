#!/usr/bin/env bash
# Download into a fresh external directory. See README before choosing a source.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
source_name=${1:?expected mfcad, abc, fusion or steptools}
work=$(realpath -m "${2:?expected new external output directory}")
case "$work/" in
  "$(git -C "$here" rev-parse --show-toplevel)/"*) echo "Choose a directory outside Git" >&2; exit 2 ;;
esac
archive=""
if [[ $# == 3 ]]; then archive=$(realpath -e "$3"); fi
mkdir "$work"
cd "$work"
mkdir models
download() {
  if [[ -n "$archive" ]]; then
    cp "$archive" "$2"
    return
  fi
  curl --fail --location --retry 2 --silent --show-error "$1" -o "$2"
}
case "$source_name" in
  mfcad)
    revision=ef6d58a40164d5192666821ce98d0cc90e379fac
    download "https://codeload.github.com/hducg/MFCAD/zip/$revision" source.zip
    echo '5feed8b06e0ba780a718609588788f0a4e79d5d3854e6d605a322bc30b11af76  source.zip' | sha256sum -c -
    unzip -q source.zip '*/dataset/step/*.step' -d models
    ;;
  abc)
    download https://archive.nyu.edu/rest/bitstreams/88598/retrieve abc_0000_step_v00.7z
    echo '695388be7a278c7798c8c8ae239772ac  abc_0000_step_v00.7z' | md5sum -c -
    7z x -omodels abc_0000_step_v00.7z
    ;;
  fusion)
    download https://fusion-360-gallery-dataset.s3.us-west-2.amazonaws.com/segmentation/s2.0.1/s2.0.1_extended_step.zip source.zip
    unzip -q source.zip -d models
    ;;
  steptools)
    if [[ -n "$archive" ]]; then echo "steptools takes no archive" >&2; exit 2; fi
    while read -r digest path; do
      mkdir -p "models/$(dirname "$path")"
      download "https://www.steptools.com/docs/stpfiles/$path" "models/$path"
      echo "$digest  models/$path" | sha256sum -c -
    done < "$here/steptools.sha256"
    ;;
  *) echo 'unknown dataset' >&2; exit 2 ;;
esac
python3 "$here/../audit.py" --external models --out coverage.json
