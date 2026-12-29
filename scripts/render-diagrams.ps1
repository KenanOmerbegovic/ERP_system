# Renders every docs/diagrams/fig-*.puml to PNG (docs/diagrams/png) and SVG (docs/diagrams/svg)
# with the plantuml/plantuml Docker image. Needs Docker running. Usage: ./scripts/render-diagrams.ps1
$ErrorActionPreference = 'Stop'

$image = if ($env:PLANTUML_IMAGE) { $env:PLANTUML_IMAGE } else { 'plantuml/plantuml' }
$diagrams = (Resolve-Path (Join-Path $PSScriptRoot '..\docs\diagrams')).Path

foreach ($format in 'png', 'svg') {
    $output = Join-Path $diagrams $format
    if (Test-Path $output) { Remove-Item -Recurse -Force $output }
}

foreach ($format in 'png', 'svg') {
    Write-Host "Rendering $format ..."
    docker run --rm -v "${diagrams}:/data" $image -charset UTF-8 -failfast2 "-t$format" -o "/data/$format" '/data/fig-*.puml'
    if ($LASTEXITCODE -ne 0) { throw "PlantUML failed ($format), exit code $LASTEXITCODE" }
}

Write-Host "Done: $diagrams\png and $diagrams\svg"
