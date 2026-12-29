#!/usr/bin/env bash
# Renders every docs/diagrams/fig-*.puml to PNG (docs/diagrams/png) and SVG (docs/diagrams/svg)
# with the plantuml/plantuml Docker image. Needs Docker running. Usage: scripts/render-diagrams.sh
set -euo pipefail

image="${PLANTUML_IMAGE:-plantuml/plantuml}"
script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
diagrams="$(cd "$script_dir/../docs/diagrams" && pwd)"

docker_args=(run --rm)
case "$(uname -s)" in
  MINGW* | MSYS* | CYGWIN*)
    # Git Bash on Windows: give Docker a Windows path and stop MSYS rewriting /data.
    export MSYS_NO_PATHCONV=1
    mount="$(cd "$diagrams" && pwd -W)"
    ;;
  *)
    mount="$diagrams"
    docker_args+=(--user "$(id -u):$(id -g)")
    ;;
esac
docker_args+=(-v "$mount:/data" "$image")

rm -rf "$diagrams/png" "$diagrams/svg"
for format in png svg; do
  echo "Rendering $format ..."
  docker "${docker_args[@]}" -charset UTF-8 -failfast2 "-t$format" -o "/data/$format" "/data/fig-*.puml"
done

echo "Done: $diagrams/png and $diagrams/svg"
