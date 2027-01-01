# The door (the first scene, piece 1): he touches her, she opens, he is inside her, and she brings herself back. On real Windows,
# through her engine and her surface host: she is never gone and never twice, 20 visits in a row never hang, and no visit
# leaves a window, a page or its memory behind. The runner has no graphics chip: the pictures are slow there, the rules are not.

function Door-State {
    $h = @{}; foreach ($pair in ((Send '{"type":"cmd","name":"door-state"}').error -split ' ')) { $k, $v = $pair -split '=', 2; $h[$k] = $v }
    $h
}
function Door-Page { (((Send '{"type":"cmd","name":"panel-state","args":{"surface":"door"}}').error -split 'result64=')[1]) }
function Door-Touch { $r = Send '{"type":"cmd","name":"door-touch"}'; if ($r.error -notmatch 'open=true') { throw "a touch did not open her: $($r.error)" } }
function Door-Home([int]$ms = 60000) {
    Wait-Until { $d = Door-State; $d.open -eq 'false' -and $d.hers -eq 'true' } $ms 'she did not come home'
    Wait-Until { $null -eq (Surface).door } 15000 'the door window was not let go'
}
# The pages of the surface host: how many processes it has, and their memory (MB).
function Door-Weight {
    $root = [int](Surface).pid
    $all = @(Get-CimInstance Win32_Process -Property ProcessId, ParentProcessId, Name, WorkingSetSize)
    $ids = [System.Collections.Generic.HashSet[int]]::new(); [void]$ids.Add($root)
    do { $n = $ids.Count; foreach ($p in $all) { if ($ids.Contains([int]$p.ParentProcessId)) { [void]$ids.Add([int]$p.ProcessId) } } } while ($ids.Count -gt $n)
    $mine = @($all | Where-Object { $ids.Contains([int]$_.ProcessId) })
    @{ count = $mine.Count; mb = [int](($mine | Measure-Object WorkingSetSize -Sum).Sum / 1MB) }
}

function Stage-Door {
    Step 'door: a touch in the other stages opens nothing, and the warm host holds no door' {
        Stop-Engine
        Write-Settings '{ "helloDone": true }'
        Start-Engine
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        Pose-Body ([int]($Work.Width * 0.62)) ([int]($Work.Height * 0.5)) | Out-Null
        Wait-Until { $s = Surface; $s -and $s.panel.ready -and $s.chat.ready } 120000 'the surface host did not get ready'
        if ((Surface).door) { throw 'a door was there before he touched her' }
    }
    Step 'door: he touches her, the page takes her place, and he is inside her' {
        Door-Touch
        Wait-Until { (Door-State).inside -eq 'true' } 60000 'the page never took her place'
        if ((Door-State).hers -ne 'false') { throw 'she was on his screen twice' }
        $d = (Surface).door
        $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
        if ($d.x -ne $b.X -or $d.y -ne $b.Y -or $d.w -ne $b.Width -or $d.h -ne $b.Height) { throw "the door is $($d.x),$($d.y) $($d.w)x$($d.h), the screen $b" }
        if (-not $d.foreground) { throw 'the door did not get his keyboard' }
        Wait-Until { [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String((Door-Page))) -match 'phase\W+in\W' } 120000 'he never got inside'
        Start-Sleep -Seconds 8
        Screenshot 'door-inside.png' | Out-Null
        Write-Host "  $([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String((Door-Page))))"
        if ((Send '{"type":"cmd","name":"debug-foreground"}').error -match '=> True') { throw 'she took her own door for a fullscreen app' }
    }
    Step 'door: Esc brings her back to the same place' {
        $r = Send '{"type":"cmd","name":"panel-key","args":{"surface":"door","key":"Escape"}}'
        if (-not $r.ok) { throw "Esc: $($r.error)" }
        Door-Home
        Screenshot 'door-home.png' | Out-Null
    }
    Step 'door: he goes to another window half way in: she comes back' {
        Door-Touch
        Wait-Until { (Door-State).inside -eq 'true' } 60000 'the page never took her place'
        $other = Start-TestWindow 'typing'
        try { Door-Home } finally { Stop-Process -Id $other.Id -Force -ErrorAction SilentlyContinue }
    }
    Step 'door: inside he goes to another island and back, 20 times, and then to his screen step by step' {
        Door-Touch
        $page = { [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String((Door-Page))) }
        Wait-Until { (& $page) -match 'phase\W+in\W' } 120000 'he never got inside'
        $first = 0
        for ($i = 1; $i -le 20; $i++) {
            $to = if ($i % 2) { 'research' } else { 'palace' }
            Wait-Until { (Send ('{"type":"cmd","name":"surface-eval","args":{"surface":"door","script64":"' + (T64 "window.__go('$to')") + '"}}')).error -match 'result64=dHJ1ZQ==' } 60000 "flight $i did not begin"   # "true"
            Wait-Until { $s = & $page; $s -match "place\W+$to" -and $s -match 'how\W+round' } 90000 "flight $i did not arrive"
            if ($i -eq 1) { Wait-Until { (& $page) -match 'alive\W+true' } 120000 'the island stayed a picture'; Start-Sleep -Seconds 6; Screenshot 'door-island.png' | Out-Null }
            if ($i -in 4, 20) { Start-Sleep -Seconds 2; $w = Door-Weight; if ($i -eq 4) { $first = $w.mb }; Write-Host "  after $i flights: $($w.mb) MB" }
        }
        if ($w.mb -gt $first + 200) { throw "memory grew: $first to $($w.mb) MB" }
        # The corner takes him to an island; a key held down brings him to its ground; she and its people stand on it; the corner takes him back.
        $tell = { param($js) Send ('{"type":"cmd","name":"surface-eval","args":{"surface":"door","script64":"' + (T64 "$js; true") + '"}}') | Out-Null }
        & $tell "document.querySelector('#map [data-id=research]').click()"
        Wait-Until { $s = & $page; $s -match 'place\W+research' -and $s -match 'how\W+round' -and $s -match 'alive\W+true' } 120000 'the corner did not take him to the island'
        Wait-Until { (& $page) -match 'folk\W+[1-9]' } 120000 'nobody lives on the island'
        Wait-Until { (& $page) -match 'down\W+true' } 120000 'she never stood on its ground'
        & $tell "dispatchEvent(new KeyboardEvent('keydown', { code: 'ArrowUp', key: 'ArrowUp' }))"
        Wait-Until { (& $page) -match 'how\W+foot' } 120000 'the key did not bring him to the ground'
        & $tell "dispatchEvent(new KeyboardEvent('keyup', { code: 'ArrowUp', key: 'ArrowUp' }))"
        Start-Sleep -Seconds 5; Screenshot 'door-foot.png' | Out-Null
        & $tell "document.querySelector('#map [data-id=palace]').click()"
        Wait-Until { $s = & $page; $s -match 'place\W+palace' -and $s -match 'how\W+round' } 90000 'the corner did not bring him back to her palace'
        # Her palace: in through its door, one step back, and then home.
        Wait-Until { (Send ('{"type":"cmd","name":"surface-eval","args":{"surface":"door","script64":"' + (T64 "window.__go('hall')") + '"}}')).error -match 'result64=dHJ1ZQ==' } 60000 'her palace did not open'
        Wait-Until { (& $page) -match 'place\W+hall' } 90000 'he never stood in her hall'
        Start-Sleep -Seconds 5
        Screenshot 'door-hall.png' | Out-Null
        Send '{"type":"cmd","name":"panel-key","args":{"surface":"door","key":"Escape"}}' | Out-Null
        Wait-Until { (& $page) -match 'place\W+palace' } 60000 'one step back did not bring him out of her hall'
        Start-Sleep -Seconds 3
        Send '{"type":"cmd","name":"panel-key","args":{"surface":"door","key":"Escape"}}' | Out-Null
        Door-Home
    }
    Step 'door: 20 visits in a row, none hangs, and nothing stays behind' {
        $marks = @()
        for ($i = 1; $i -le 20; $i++) {
            Door-Touch
            Wait-Until { (Door-State).inside -eq 'true' } 60000 "visit $i never opened"
            Start-Sleep -Milliseconds $(if ($i % 3) { 300 } else { 2500 })   # most turn back half way, some go in
            Send '{"type":"cmd","name":"door-leave"}' | Out-Null
            Door-Home
            if ($i -in 4, 12, 20) { Start-Sleep -Seconds 3; $w = Door-Weight; $marks += $w; Write-Host "  after $i visits: $($w.count) processes, $($w.mb) MB" }
        }
        if ($marks[2].count -gt $marks[0].count) { throw "processes grew: $($marks[0].count) to $($marks[2].count)" }
        if ($marks[2].mb -gt $marks[0].mb + 120) { throw "memory grew: $($marks[0].mb) to $($marks[2].mb) MB" }
    }
    Step 'door: her host dies while he is inside: she is on his screen again' {
        Door-Touch
        Wait-Until { (Door-State).inside -eq 'true' } 60000 'the page never took her place'
        Stop-Process -Id ([int](Surface).pid) -Force
        Wait-Until { $d = Door-State; $d.open -eq 'false' -and $d.hers -eq 'true' } 20000 'she stayed gone with her host'
    }
    Stop-Engine
}
