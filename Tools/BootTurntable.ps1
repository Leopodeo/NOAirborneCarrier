# Rebuild the Palisade's monochrome start-up film directly from the flight mesh.
# No Blender install, codecs, CUDA driver, or game content required.
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
Add-Type -Path (Join-Path $PSScriptRoot 'BootRaster.cs')
$inputFile=[IO.BinaryReader]::new([IO.File]::OpenRead((Join-Path $root 'Art/Palisade.airframe')))
try{
    if([Text.Encoding]::ASCII.GetString($inputFile.ReadBytes(8)) -ne 'AC91AF01'){throw 'Unsupported airframe format'}
    $meta=[Text.Encoding]::UTF8.GetString($inputFile.ReadBytes($inputFile.ReadInt32()))|ConvertFrom-Json
    $start=$inputFile.BaseStream.Position
    $scene=[AC91.BootRaster]::new()
    foreach($shape in $meta.objects){
        if($shape.col -notin '01','02','03','04','05','06','07','08','09'){continue}
        if($shape.col -eq '08' -and $shape.name -notlike '*gear door*'){continue}
        $inputFile.BaseStream.Position=$start+$shape.offset
        $scene.Add($inputFile,$shape.vertices,$shape.fracture,$shape.center,[int[]]@($shape.faces|ForEach-Object {$_.count}))
    }
}finally{$inputFile.Dispose()}
$scene.Write((Join-Path $root 'Art/Palisade.turn'))
