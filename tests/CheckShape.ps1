param([string]$Managed,[string]$Core)
$ErrorActionPreference='Stop'
[void][Reflection.Assembly]::LoadFrom("$Core\Mono.Cecil.dll")
$game=[Mono.Cecil.ModuleDefinition]::ReadModule("$Managed\assembly_valheim.dll")
try {
 if($game.Mvid -ne [guid]'b3cf4adf-0876-4019-8324-77f50fd4f5af'){throw 'Unreviewed game version'}
 $packages=Join-Path (Split-Path $Core -Parent) 'plugins'
 $magic=@(Get-ChildItem -LiteralPath $packages -Filter 'MagicPlugin.dll' -File -Recurse)
 if($magic.Count -ne 1){throw 'Expected one staged MagicPlugin test binary'}
 $extra=[Mono.Cecil.ModuleDefinition]::ReadModule($magic[0].FullName)
 try{
  $plugin=$extra.GetType('MagicPlugin.Plugin')
  $fn=$plugin.Methods|Where-Object Name -ceq Update
  $code=$fn.Body.Instructions;$block=$fn.Body.ExceptionHandlers
  $select=($plugin.NestedTypes|ForEach-Object {$_.Methods}|Where-Object Name -ceq '<Update>b__22_0').Body.Instructions
  $key=($plugin.NestedTypes|ForEach-Object {$_.Methods}|Where-Object Name -ceq '<Update>b__1').Body.Instructions
  if($extra.Mvid -ne [guid]'54162f35-ce8b-4fc7-9051-df9e944991b0' -or $code.Count -ne 215 -or
    $code[8].Operand -ne $code[10] -or $code[10].Operand.Name -ne 'GetAllCharacters' -or
    $code[16].Operand.Name -ne '<Update>b__22_0' -or $code[28].Operand.Name -ne '<Update>b__1' -or
    $code[20].Operand.Name -ne 'Where' -or $code[34].Operand.Name -ne 'Where' -or
    $code[40].Operand.Name -ne '<Update>b__22_2' -or $code[44].Operand.Name -ne 'Select' -or
    $code[55].Operand.Name -ne 'UnSummon' -or $code[59].Operand -ne $code[65] -or
    $code[67].Operand.Name -ne 'GetDoodadController' -or $block.Count -ne 1 -or
    $block[0].TryStart -ne $code[47] -or $block[0].HandlerEnd -ne $code[65] -or
    $select.Count -ne 16 -or $select[4].Operand.Name -ne 'StartsWith' -or $select[12].Operand.Name -ne 'IsOwner' -or
    $key.Count -ne 12 -or $key[0].Operand.Name -cne '_unSummonKey' -or $key[1].Operand.Name -ne 'get_Value' -or
    $key[4].Operand.Name -ne 'IsDown' -or $key[5].Operand -ne $key[10] -or $key[10].OpCode.Name -ne 'ldc.i4.0' -or
    $key[8].Operand.Name -ne 'TakeInput'){throw 'Unexpected key or mount control flow'}
 }finally{$extra.Dispose()}
 $bags=@(Get-ChildItem -LiteralPath $packages -Filter 'AdventureBackpacks.dll' -File -Recurse)
 if($bags.Count -ne 1){throw 'Verify backpack fixture'}
 $bp=[Mono.Cecil.ModuleDefinition]::ReadModule($bags[0].FullName)
 try{
  $pre=($bp.GetType('AdventureBackpacks.Patches.ContainerPatches/ZNetViewIsOwnerPatch').Methods|Where-Object Name -eq Prefix).Body.Instructions
  $valid=($game.GetType('ZNetView').Methods|Where-Object Name -eq IsValid).Body.Instructions
  $read=($game.GetType('ZNetView').Methods|Where-Object Name -eq GetZDO).Body.Instructions
  if($bp.Mvid -ne [guid]'b564285b-f97a-48ae-9e19-7f1ecc86165d' -or $pre.Count -ne 27 -or
     $pre[5].Operand.Name -ne 'GetZDO' -or $pre[6].OpCode.Name -ne 'brfalse.s' -or $pre[6].Operand -ne $pre[9] -or
     $pre[7].OpCode.Name -ne 'ldc.i4.1' -or $pre[8].OpCode.Name -ne 'ret' -or
     $pre[17].Operand -cne 'AB_BackpackProxy' -or $valid.Count -ne 9 -or $valid[1].Operand.Name -ne 'm_zdo' -or
     $valid[2].Operand -ne $valid[7] -or $valid[7].OpCode.Name -ne 'ldc.i4.0' -or
     $read.Count -ne 3 -or $read[1].Operand.Name -ne 'm_zdo' -or
     $select[8].Operand.Name -ne 'IsValid' -or $select[9].Operand -ne $select[14]){
     throw 'Unrecognized owner check'
  }
 }finally{$bp.Dispose()}
 'Verified valid views retain the original ownership check.'
 $be=[Mono.Cecil.ModuleDefinition]::ReadModule("$Core\BepInEx.dll")
 $inputApi=[Mono.Cecil.ModuleDefinition]::ReadModule("$Managed\UnityEngine.InputLegacyModule.dll")
 try{
   $event=($be.GetType('BepInEx.Configuration.KeyboardShortcut').Methods|Where-Object Name -eq 'IsDown').Body.Instructions
   $edge=($be.GetType('BepInEx.LegacyInputSystem').Methods|Where-Object {$_.Name -eq 'GetKeyDown' -and $_.Parameters[0].ParameterType.Name -eq 'KeyCode'}).Body.Instructions
   if($be.Mvid -ne [guid]'fca32019-e8e4-4f4f-9f48-9fcb90a6b753' -or $inputApi.Mvid -ne [guid]'aca03bea-0845-4082-bb80-2adf53969bfe' -or
      $edge.Count -ne 3 -or $edge[1].Operand.Name -ne 'GetKeyDown' -or $event.Count -ne 16 -or
      $event[1].Operand.Name -ne 'get_MainKey' -or $event[9].Operand.Name -ne 'GetKeyDown' -or
      $event[10].Operand -ne $event[14] -or $event[14].OpCode.Name -ne 'ldc.i4.0'){
        throw 'Unknown legacy key dispatch'
   }
 }finally{$be.Dispose();$inputApi.Dispose()}
 'Verified summons key, original mount continuation and input dispatch.'
 $builder=$game.GetType('HeightmapBuilder')
 $worker=($builder.Methods|Where-Object Name -eq BuildThread).Body.Instructions
 $poll=($builder.Methods|Where-Object Name -eq RequestTerrainSync).Body.Instructions
 $query=($builder.Methods|Where-Object Name -eq RequestTerrain).Body.Instructions
 $same=(($builder.NestedTypes|Where-Object Name -eq 'HMBuildData').Methods|Where-Object Name -eq 'IsEqual').Body.Instructions
 if($worker.Count -ne 106 -or $worker[28].Operand.Name -ne 'm_lock' -or $worker[34].Operand.Name -ne 'Enter' -or
    $worker[36].Operand.Name -ne 'm_toBuild' -or $worker[37].OpCode.Name -ne 'ldc.i4.0' -or
    $worker[38].Operand.Name -ne 'get_Item' -or $worker[44].Operand.Name -ne 'Exit' -or
    $worker[50].Operand.Name -ne 'Build' -or $worker[58].Operand.Name -ne 'Enter' -or
    $worker[62].Operand.Name -ne 'Remove' -or $worker[65].Operand.Name -ne 'm_ready' -or
    $worker[67].Operand.Name -ne 'Add' -or $worker[82].Operand.Name -ne 'Exit' -or
    $worker[84].Operand -ne 10 -or $worker[85].Operand.Name -ne 'Sleep'){throw 'Worker queue contract changed'}
 if($poll.Count -ne 12 -or $poll[6].Operand.Name -ne 'RequestTerrain' -or $poll[9].Operand.Offset -ne $poll[0].Offset -or
    $query.Count -ne 85 -or $query[7].Operand.Name -ne 'Enter' -or $query[44].Operand.Name -ne 'm_toBuild' -or
    $query[52].Operand.Name -ne 'IsEqual' -or $query[74].Operand.Name -ne 'Add' -or $query[79].Operand.Name -ne 'Exit' -or
    $same.Count -ne 24 -or $same[18].Operand.Name -ne 'm_worldGen'){throw 'Unexpected request or equality check'}
 $methods=$game.GetType('Heightmap').Methods
 $area=($methods|Where-Object {$_.Name -eq 'HaveQueuedRebuild' -and $_.Parameters.Count -eq 2}).Body.Instructions
 $queued=($methods|Where-Object {$_.Name -eq 'HaveQueuedRebuild' -and $_.Parameters.Count -eq 0}).Body.Instructions
 $overlap=($methods|Where-Object {$_.Name -eq 'FindHeightmap' -and $_.Parameters.Count -eq 3}).Body.Instructions
 $inside=($methods|Where-Object Name -eq IsPointInside).Body.Instructions
 if($area.Count -ne 29 -or $area[0].Operand.Name -ne 's_tempHmaps' -or $area[1].Operand.Name -ne 'Clear' -or
    $area[5].Operand.Name -ne 'FindHeightmap' -or $area[12].Operand.Name -ne 'HaveQueuedRebuild' -or
    $overlap.Count -ne 24 -or $overlap[0].Operand.Name -ne 's_heightmaps' -or $overlap[10].Operand.Name -ne 'IsPointInside' -or
    $inside.Count -ne 79 -or $queued.Count -ne 5 -or $queued[1].Operand.Name -ne 'm_doLateUpdate' -or
    $queued[2].OpCode.Name -ne 'ldc.i4.2' -or $queued[3].OpCode.Name -ne 'ceq'){throw 'Terrain query shape changed'}
 $extra=$game.GetType('ZDOExtraData')
 $accessors=@($extra.Methods | Where-Object {$_.Name -match '^Get(Int|Float|Long|Vec3|Quaternion|String)$'})
 if($accessors.Count -ne 12){throw 'Object getter count changed'}
 foreach($method in $accessors){
  $seq=$method.Body.Instructions
  if($seq.Count -ne 6 -or $seq[0].OpCode.Name -ne 'ldsfld' -or $seq[4].Operand.DeclaringType.Name -ne 'ZDOHelper' -or
   $seq[4].Operand.Name -notin 'GetValue','GetValueOrDefault' -or $seq[5].OpCode.Name -ne 'ret'){throw 'Unknown data access'}
 }
 foreach($method in ($game.GetType('ZDOHelper').Methods|Where-Object {$_.Name -in 'GetValue','GetValueOrDefault'})){
  $seq=$method.Body.Instructions
  if($seq.Count -notin 13,15 -or $seq[2].Operand.Name -ne 'ContainsKey' -or $seq[$seq.Count-5].Operand.Name -ne 'get_Item' -or
    $seq[$seq.Count-2].Operand.Name -notin 'GetValueOrDefault','TryGetValue'){throw 'Object helper changed'}
 }
 $size=($game.GetType('ZNetScene').Methods|Where-Object Name -eq NrOfInstances).Body.Instructions
 $cycle=($game.GetType('ZNetScene').Methods|Where-Object Name -eq CreateDestroyObjects).Body.Instructions
 if($size.Count -ne 4 -or $size[1].Operand.Name -ne 'm_instances' -or $size[2].Operand.Name -ne 'get_Count' -or
    $cycle.Count -ne 32 -or $cycle[24].Operand.Name -ne 'CreateObjects' -or $cycle[30].Operand.Name -ne 'RemoveObjects'){throw 'Scene order changed'}
 $path=$game.GetType('Pathfinding')
 $seq=($path.Methods|Where-Object Name -eq 'ConnectAlongEdge').Body.Instructions
 if($seq.Count -ne 118 -or $seq[50].Operand.Name -ne 'CompareLinks' -or $seq[55].Operand.Name -ne 'ClearLinks' -or
    $seq[57].Operand.Name -ne 'tempStitchPoints' -or $seq[72].Operand.Name -ne 'set_startPosition' -or
    $seq[79].Operand.Name -ne 'set_endPosition' -or $seq[82].Operand.Name -ne 'set_width' -or
    $seq[85].Operand.Name -ne 'm_linkCost' -or $seq[86].Operand.Name -ne 'set_costModifier' -or
    $seq[89].Operand.Name -ne 'set_bidirectional' -or $seq[93].Operand.Name -ne 'get_agentTypeID' -or
    $seq[97].Operand.Name -ne 'set_area' -or $seq[99].Operand.Name -ne 'AddLink' -or
    $seq[98].OpCode.Name -ne 'ldloc.s' -or $seq[100].OpCode.Name -ne 'stloc.s' -or
    $seq[101].OpCode.Name -ne 'ldloca.s' -or $seq[100].Operand.Index -ne $seq[101].Operand.Index -or
    $seq[102].Operand.Name -ne 'get_valid' -or $seq[103].Operand.Offset -ne $seq[109].Offset -or
    $seq[108].Operand.Name -ne 'Add' -or $seq[116].OpCode.Name -ne 'endfinally'){throw 'Path edge inputs changed'}
 $clear=($path.Methods|Where-Object {$_.Name -eq 'ClearLinks' -and $_.Body.Instructions.Count -eq 23}).Body.Instructions
 if($clear.Count -ne 23 -or $clear[8].Operand.Name -ne 'm_linkRemoveQueue' -or
    $clear[11].Operand.Name -ne 'Enqueue' -or $clear[21].Operand.Name -ne 'Clear'){throw 'Changed path retirement'}
 $ai=[Mono.Cecil.ModuleDefinition]::ReadModule("$Managed\UnityEngine.AIModule.dll")
 try{
   if($ai.Mvid -ne [guid]'220e0743-03c3-41c4-8e8e-be5ac5fddf62'){throw 'Unsupported navigation library'}
 }finally{$ai.Dispose()}
 $heights=($methods|Where-Object Name -eq Generate).Body.Instructions
 $grid=($methods|Where-Object Name -eq RebuildCollisionMesh).Body.Instructions
 if($heights.Count -ne 149 -or $heights[122].OpCode.Name -ne 'br.s' -or
    $heights[124].Operand.Name -ne 'm_heights' -or $heights[127].Operand.Name -ne 'm_buildData' -or
    $heights[128].Operand.Name -ne 'm_baseHeights' -or $heights[131].Operand.Name -ne 'set_Item' -or
    $heights[137].OpCode.Name -ne 'ldloc.0' -or $heights[138].OpCode.Name -ne 'blt.s' -or
    $heights[139].OpCode.Name -ne 'ldarg.0'){throw 'Unexpected copy loop'}
 if($grid.Count -ne 226 -or $grid[87].Operand.Name -ne 's_tempIndices' -or $grid[88].Operand.Name -ne 'Clear' -or
    $grid[163].OpCode.Name -ne 'ldarg.0' -or $grid[165].Operand.Name -ne 's_tempIndices' -or
    $grid[166].Operand.Name -ne 'ToArray' -or $grid[169].Operand.Name -ne 'SetIndices' -or
    $grid[169].Operand.Parameters[0].ParameterType.FullName -ne 'System.Int32[]'){throw 'Unexpected grid loop'}
 $paint=($methods|Where-Object Name -eq RebuildRenderMesh).Body.Instructions
 if($paint.Count -ne 206 -or $paint[48].Operand.Name -ne 's_tempUVs' -or
    $paint[52].Operand.Name -ne 's_tempColors' -or $paint[53].Operand.Name -ne 'Clear' -or
    $paint[141].Operand.Name -ne 'GetBiomeColor' -or $paint[157].OpCode.Name -ne 'blt' -or
    $paint[158].OpCode.Name -ne 'ldarg.0' -or $grid[21].Operand.Name -ne 's_tempVertices' -or
    $grid[32].Operand.Name -ne 'CalcVertex' -or $grid[65].OpCode.Name -ne 'ldarg.0'){throw 'Unexpected tile loop'}
 $near=($game.GetType('ZNetScene').Methods|Where-Object Name -eq CreateObjectsSorted).Body.Instructions
 $far=($game.GetType('ZDOMan').Methods|Where-Object Name -eq FindDistantObjects).Body.Instructions
 $rooms=($game.GetType('DungeonGenerator').Methods|Where-Object {$_.Name -eq 'PlaceRoom' -and $_.Parameters.Count -eq 5}).Body.Instructions
 if($near.Count -ne 111 -or $near[9].OpCode.Name -ne 'stloc.0' -or $near[10].OpCode.Name -ne 'ldarg.1' -or
    $near[18].Operand.Name -ne 'get_Created' -or $near[24].Operand.Name -ne 'DistanceSqr' -or
    $near[37].OpCode.Name -ne 'endfinally' -or $near[38].OpCode.Name -ne 'ldarg.0' -or $near[51].Operand.Name -ne 'Sort' -or
    $far.Count -ne 43 -or $far[15].Operand -ne $far[17] -or $far[25].Operand.Name -ne 'get_Distant' -or
    $far[37].OpCode.Name -ne 'endfinally' -or $far[38].OpCode.Name -ne 'ldarg.3' -or $far[40].Operand.Name -ne 'Add'){
    throw 'Unexpected selection layout'
 }
 $utils=[Mono.Cecil.ModuleDefinition]::ReadModule("$Managed\assembly_utils.dll")
 try{
  $comparer=($game.GetType('ZNetScene').Methods|Where-Object Name -eq ZDOCompare).Body.Instructions
  $flags=($game.GetType('ZDO').Methods|Where-Object Name -eq get_Type).Body.Instructions
  $compare=($utils.GetType('Utils').Methods|Where-Object Name -eq CompareFloats).Body.Instructions
  if($near[44].Operand.Name -ne 'Max' -or $near[45].OpCode.Name -ne 'stloc.1' -or
     $near[49].Operand.Name -ne 'ZDOCompare' -or $near[51].Operand.Parameters[0].ParameterType.Name -ne 'Comparison`1' -or
     $flags.Count -ne 5 -or $flags[2].OpCode.Name -ne 'ldc.i4.3' -or $flags[3].OpCode.Name -ne 'and' -or
     $comparer.Count -ne 19 -or $comparer[4].OpCode.Name -ne 'bne.un.s' -or
     $comparer[9].Operand.Name -ne 'CompareFloats' -or $comparer[11].OpCode.Name -ne 'ldarg.1' -or
     $comparer[17].Operand.Name -ne 'CompareTo' -or $compare.Count -ne 12 -or
     $compare[2].OpCode.Name -ne 'bgt.s' -or $compare[5].OpCode.Name -ne 'blt.s' -or
     ($compare[6,8,10].OpCode.Name -join ',') -ne 'ldc.i4.0,ldc.i4.m1,ldc.i4.1'){throw 'Unexpected ordering logic'}
  if($utils.Mvid -ne [guid]'a12c5259-df2c-44c7-a06f-8aba1b23683b' -or $rooms.Count -ne 447 -or
    ($rooms[12,17,22].Operand |ForEach-Object {$_.GenericArguments[0].Name}) -join ',' -ne 'ZNetView,RandomObject,RandomSpawn' -or
    ($rooms[12,17,22].Operand.Name|Where-Object {$_ -ne 'GetEnabledComponentsInChildren'})){throw 'Unexpected room query'}
 }finally{$utils.Dispose()}
 $soft=[Mono.Cecil.ModuleDefinition]::ReadModule("$Managed\SoftReferenceableAssets.dll")
 try{
  $factory=$rooms[351].Operand
  if($soft.Mvid -ne [guid]'2fe88dd4-c34a-43fa-a630-97eafc55f5a9' -or
    $rooms[349].OpCode.Name -ne 'ldarg.0' -or $rooms[350].Operand.Name -ne 'get_transform' -or
    $rooms[351].OpCode.Name -ne 'call' -or $factory.DeclaringType.FullName -ne 'SoftReferenceableAssets.SoftReferenceUtility' -or
    $factory.Name -ne 'Instantiate' -or $factory.Parameters.Count -ne 4 -or $factory.ReturnType.FullName -ne 'UnityEngine.GameObject' -or
    $rooms[352].Operand.Name -ne 'GetComponent' -or $rooms[444].Operand.Name -ne 'Release'){
    throw 'Unrecognized asset call sequence'
  }
 }finally{$soft.Dispose()}
 'Verified terrain, scene selection, distance and priority ordering, room creation, navigation edge arguments and module versions.'
}finally{$game.Dispose()}
