param([string]$Game='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option')
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$outPath=Join-Path $root 'Build'
New-Item $outPath -ItemType Directory -Force | Out-Null

$managed=Join-Path $Game 'NuclearOption_Data/Managed'
$core=Join-Path $Game 'BepInEx/core'
$references=@(
    Get-ChildItem -LiteralPath $managed -Filter '*.dll'|ForEach-Object {$_.FullName}
    Join-Path $core 'BepInEx.dll'
    Join-Path $core '0Harmony.dll'
)
if(-not ('AC91.SourceFiles' -as [type])){
    Add-Type -TypeDefinition 'namespace AC91 { public static class SourceFiles {
        public static System.Func<System.IO.Stream> Open(string path){return () => System.IO.File.OpenRead(path);}
    }}'
}
function Build-Assembly([string]$name,[string]$folder,[string[]]$refs){
    $sources=Get-ChildItem "$root/$folder" -Filter '*.cs' -File -Recurse|Sort-Object FullName
    if(!$sources){throw "No sources in $folder"}
    $code=[Microsoft.CodeAnalysis.SyntaxTree[]]@($sources|ForEach-Object {
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($_.FullName),[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default,$_.Name)
    })
    $metadata=[Microsoft.CodeAnalysis.MetadataReference[]]@($refs|ForEach-Object{[Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_)})
    $opts=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release).WithDeterministic($true)
    $build=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create($name,$code,$metadata,$opts)
    $images=[Microsoft.CodeAnalysis.ResourceDescription[]]@()
    if($name -eq 'NOAirborneCarrier'){
        # Original Blender renders from this project, embedded only in the game plugin.
        $images=[Microsoft.CodeAnalysis.ResourceDescription[]]@(
            [Microsoft.CodeAnalysis.ResourceDescription]::new('AC91.Wing',[AC91.SourceFiles]::Open((Resolve-Path "$root/Art/Over the gulf.png").Path),$false)
            [Microsoft.CodeAnalysis.ResourceDescription]::new('AC91.Turntable',[AC91.SourceFiles]::Open((Resolve-Path "$root/Art/Palisade.turn").Path),$false)
            [Microsoft.CodeAnalysis.ResourceDescription]::new('AC91.Engines',[AC91.SourceFiles]::Open((Resolve-Path "$root/Art/Palisade.engines").Path),$false)
            [Microsoft.CodeAnalysis.ResourceDescription]::new('AC91.Mechanics',[AC91.SourceFiles]::Open((Resolve-Path "$root/Art/Mechanics.pcm").Path),$false)
            [Microsoft.CodeAnalysis.ResourceDescription]::new('AC91.Lift',[AC91.SourceFiles]::Open((Resolve-Path "$root/Art/Lowering.png").Path),$false)
        )
    }
    $file=Join-Path $outPath "$name.dll"
    $stream=[IO.File]::Create($file+'.part')
    try{$result=$build.Emit($stream,$null,$null,$null,$images,$null,[Threading.CancellationToken]::None)}finally{$stream.Dispose()}
    $result.Diagnostics | Where-Object {$_.Severity -in 'Warning','Error' -and $_.Id -ne 'CS1701'} |ForEach-Object ToString
    if(!$result.Success){throw "Build failed for $name"}
    Move-Item -LiteralPath ($file+'.part') -Destination $file -Force
    Write-Output "Built $name ($($sources.Count) files)"
}
Build-Assembly 'NOAirborneCarrier' 'Src' $references
foreach($asset in 'Palisade.airframe','Palisade.png','Palisade.paint','Palisade.zones','Palisade.bridge','Palisade.cabin'){
    Copy-Item -LiteralPath "$root/Art/$asset" -Destination $outPath -Force
}
