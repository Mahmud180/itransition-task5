param(
    [string]$Base = "http://127.0.0.1:5100",
    [string]$Outbox = (Join-Path $PSScriptRoot "outbox")
)

$script:fail = 0
$script:total = 0
$script:tag = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds().ToString() + (Get-Random -Minimum 1000 -Maximum 9999)

function Pass([string]$name) {
    $script:total++
    Write-Host ("ok    " + $name)
}

function Fail([string]$name, [string]$why) {
    $script:total++
    $script:fail++
    Write-Host ("FAIL  " + $name + " -- " + $why)
}

function Assert([bool]$cond, [string]$name, [string]$why = "") {
    if ($cond) { Pass $name } else { Fail $name $why }
}

function New-Session {
    return New-Object Microsoft.PowerShell.Commands.WebRequestSession
}

function Get-Page($sess, [string]$path) {
    return Invoke-WebRequest -Uri ($Base + $path) -WebSession $sess -SkipHttpErrorCheck -TimeoutSec 30
}

function Post-Form($sess, [string]$path, [hashtable]$fields) {
    return Invoke-WebRequest -Uri ($Base + $path) -Method Post -Body $fields -WebSession $sess -SkipHttpErrorCheck -TimeoutSec 30
}

function Final-Url($resp) {
    $uri = $resp.BaseResponse.RequestMessage.RequestUri
    return $uri.AbsolutePath + $uri.Query
}

function Get-Token([string]$html) {
    $tag = [regex]::Match($html, '<input[^>]*name="__RequestVerificationToken"[^>]*>')
    if (-not $tag.Success) { return "" }
    $value = [regex]::Match($tag.Value, 'value="([^"]+)"')
    if ($value.Success) { return $value.Groups[1].Value }
    return ""
}

function Register-User($sess, [string]$name, [string]$email, [string]$password) {
    $page = Get-Page $sess "/Account/Register"
    $token = Get-Token $page.Content
    return Post-Form $sess "/Account/Register" @{
        Name = $name
        Email = $email
        Password = $password
        __RequestVerificationToken = $token
    }
}

function Login-User($sess, [string]$email, [string]$password) {
    $page = Get-Page $sess "/Account/Login"
    $token = Get-Token $page.Content
    return Post-Form $sess "/Account/Login" @{
        Email = $email
        Password = $password
        __RequestVerificationToken = $token
    }
}

function Post-Selection($sess, [string]$handler, [long[]]$ids) {
    $page = Get-Page $sess "/Users"
    $token = Get-Token $page.Content
    $pairs = @()
    foreach ($id in $ids) { $pairs += "selectedIds=$id" }
    $pairs += "__RequestVerificationToken=" + [uri]::EscapeDataString($token)
    return Invoke-WebRequest -Uri "$Base/Users?handler=$handler" -Method Post -Body ($pairs -join "&") `
        -ContentType "application/x-www-form-urlencoded" -WebSession $sess -SkipHttpErrorCheck -TimeoutSec 30
}

function Wait-For-Email([string]$to, [int]$timeoutSeconds = 25) {
    $deadline = (Get-Date).AddSeconds($timeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        if (Test-Path $Outbox) {
            $files = Get-ChildItem $Outbox -Filter "*.txt" | Sort-Object LastWriteTime -Descending
            foreach ($file in $files) {
                $text = Get-Content $file.FullName -Raw -Encoding UTF8
                if ($text -match ("(?m)^To: " + [regex]::Escape($to) + "\s*$")) { return $text }
            }
        }
        Start-Sleep -Milliseconds 300
    }
    return $null
}

function Get-ConfirmToken([string]$mailText) {
    $m = [regex]::Match($mailText, 'ConfirmEmail\?token=([0-9a-fA-F]+)')
    if ($m.Success) { return $m.Groups[1].Value }
    return ""
}

function Get-Row([string]$html, [string]$email) {
    $rows = [regex]::Matches($html, '<tr data-name="[^"]*" data-email="[^"]*">.*?</tr>', 'Singleline')
    foreach ($row in $rows) {
        if ($row.Value.Contains('data-email="' + $email.ToLowerInvariant() + '"')) { return $row.Value }
    }
    return ""
}

function Get-UserId([string]$html, [string]$email) {
    $row = Get-Row $html $email
    $m = [regex]::Match($row, 'name="selectedIds" value="(\d+)"')
    if ($m.Success) { return [long]$m.Groups[1].Value }
    return 0
}

function Get-RowOrder([string]$html) {
    $emails = @()
    foreach ($m in [regex]::Matches($html, '<tr data-name="[^"]*" data-email="([^"]*)">')) { $emails += $m.Groups[1].Value }
    return $emails
}

$tag = $script:tag
$emails = @{
    alice = "alice.$tag@example.com"
    bob   = "bob.$tag@example.com"
    carol = "carol.$tag@example.com"
    dave  = "dave.$tag@example.com"
    eve   = "eve.$tag@example.com"
    henry = "henry.$tag@example.com"
    frank = "frank.$tag@example.com"
    gina  = "gina.$tag@example.com"
}

Write-Host "--- health and anonymous access"
$health = Invoke-RestMethod -Uri "$Base/health" -TimeoutSec 30
Assert ($health.status -eq "ok") "GET /health" ""

$anon = New-Session
$r = Get-Page $anon "/"
Assert ((Final-Url $r) -like "/Account/Login*") "GET / redirects anonymous user to login" (Final-Url $r)
$r = Get-Page $anon "/Users"
Assert ((Final-Url $r) -like "/Account/Login*") "GET /Users redirects anonymous user to login" (Final-Url $r)
$r = Get-Page $anon "/Account/Login"
Assert ($r.StatusCode -eq 200 -and $r.Content -match "Sign in") "login page opens for anonymous user" ""
$r = Get-Page $anon "/Account/Register"
Assert ($r.StatusCode -eq 200 -and $r.Content -match "Create account") "register page opens for anonymous user" ""
$r = Get-Page $anon "/Account/Logout"
Assert ((Final-Url $r) -like "/Account/Login*") "logout page requires sign-in" (Final-Url $r)

Write-Host "--- registration and confirmation"
$alice = New-Session
$r = Register-User $alice "Alice Admin" $emails.alice "x"
Assert ((Final-Url $r) -like "/Account/Login*") "registration redirects to login" (Final-Url $r)
Assert ($r.Content -match "Account created") "registration success message shown" ""

$mail = Wait-For-Email $emails.alice
Assert ($null -ne $mail) "confirmation e-mail is delivered asynchronously" ""
$aliceToken = Get-ConfirmToken $mail
Assert ($aliceToken.Length -eq 64) "e-mail contains a confirmation link with a token" "token length $($aliceToken.Length)"

$dup = New-Session
$r = Register-User $dup "Alice Clone" $emails.alice.ToUpperInvariant() "y"
Assert ($r.StatusCode -eq 200 -and $r.Content -match "already exists") "duplicate e-mail is rejected by the unique index" "status $($r.StatusCode)"
Assert ($r.Content -match "An account with this e-mail already exists") "duplicate e-mail message is shown" ""
Assert ($r.Content -match 'class="alert alert-info"' -and $r.Content -notmatch 'alert-danger') "duplicate e-mail is reported as an information message" ""

$confirm = New-Session
$r = Get-Page $confirm "/Account/ConfirmEmail?token=$aliceToken"
Assert ($r.Content -match "is confirmed" -and $r.Content -match "You can sign in now") "confirmation link activates the account" ""
$r = Get-Page $confirm "/Account/ConfirmEmail?token=$aliceToken"
Assert ($r.Content -match "invalid or has expired") "confirmation link works only once" ""
$r = Get-Page $confirm "/Account/ConfirmEmail?token=deadbeef"
Assert ($r.Content -match "invalid or has expired") "unknown confirmation token is rejected" ""

Write-Host "--- login and table"
$r = Login-User $alice $emails.alice "x"
Assert ((Final-Url $r) -like "/Users*") "login with a one-character password works" (Final-Url $r)
Assert ($r.Content -match "Alice Admin" -and $r.Content -match [regex]::Escape($emails.alice)) "table shows name and e-mail" ""
$aliceRow = Get-Row $r.Content $emails.alice
Assert ($aliceRow -match 'data-status="Active"') "confirmed user has status Active" ""
Assert ($aliceRow -match ">Active<") "status text is shown in the table" ""
Assert ($r.Content -match 'id="selectAll"') "table header has a select-all checkbox" ""
Assert ($aliceRow -match 'name="selectedIds"') "row has a selection checkbox" ""
Assert ($aliceRow -notmatch "<button") "table row has no buttons" ""
Assert ($r.Content -match 'id="btnBlock"[^>]*>\s*<i class="bi bi-lock"[^>]*></i> Block\s*</button>') "toolbar has a Block text button" ""
Assert ($r.Content -match "bi-unlock" -and $r.Content -match "bi-trash" -and $r.Content -match "bi-envelope-x") "toolbar has the three icon buttons" ""
Assert ($r.Content -match 'data-bs-toggle="tooltip"') "tooltips are present" ""
Assert ($r.Content -match 'class="navbar') "navigation header is present" ""

$bad = New-Session
$r = Login-User $bad $emails.alice "wrong"
Assert ($r.Content -match "Invalid e-mail or password") "wrong password gives an error message" ""

Write-Host "--- register remaining test users"
$bob = New-Session
$r = Register-User $bob "Bob Unverified" $emails.bob "b"
Assert ($r.Content -match "Account created") "bob registered" ""
$null = Wait-For-Email $emails.bob

$carol = New-Session
$r = Register-User $carol "Carol Unverified" $emails.carol "c"
Assert ($r.Content -match "Account created") "carol registered" ""
$null = Wait-For-Email $emails.carol

$dave = New-Session
$r = Register-User $dave "Dave Admin" $emails.dave "d"
Assert ($r.Content -match "Account created") "dave registered" ""
$daveMail = Wait-For-Email $emails.dave
$r = Get-Page $confirm ("/Account/ConfirmEmail?token=" + (Get-ConfirmToken $daveMail))
Assert ($r.Content -match "is confirmed") "dave confirmed" ""

$eve = New-Session
$r = Register-User $eve "Eve Active" $emails.eve "e"
Assert ($r.Content -match "Account created") "eve registered" ""
$eveMail = Wait-For-Email $emails.eve
$r = Get-Page $confirm ("/Account/ConfirmEmail?token=" + (Get-ConfirmToken $eveMail))
Assert ($r.Content -match "is confirmed") "eve confirmed" ""

$henry = New-Session
$r = Register-User $henry "Henry Later" $emails.henry "h"
Assert ($r.Content -match "Account created") "henry registered" ""
$henryMail = Wait-For-Email $emails.henry
$henryToken = Get-ConfirmToken $henryMail

$r = Register-User (New-Session) "Frank Unverified" $emails.frank "f"
Assert ($r.Content -match "Account created") "frank registered" ""
$null = Wait-For-Email $emails.frank

$r = Register-User (New-Session) "Gina Unverified" $emails.gina "g"
Assert ($r.Content -match "Account created") "gina registered" ""
$null = Wait-For-Email $emails.gina

Write-Host "--- unverified user can sign in, sorting by last seen"
$r = Login-User $bob $emails.bob "b"
Assert ((Final-Url $r) -like "/Users*") "unverified user can sign in" (Final-Url $r)
Assert ((Get-Row $r.Content $emails.bob) -match 'data-status="Unverified"') "unverified user is shown as Unverified" ""
Assert ((Get-RowOrder $r.Content)[0] -eq $emails.bob) "table is sorted by last seen (newest first)" (Get-RowOrder $r.Content)[0]

$r = Login-User $dave $emails.dave "d"
Assert ((Final-Url $r) -like "/Users*") "second admin signs in" ""
$r = Get-Page $alice "/Users"
Assert ((Get-Row $r.Content $emails.alice) -match "You") "current user is marked in the table" ""

$bobId = Get-UserId $r.Content $emails.bob
$carolId = Get-UserId $r.Content $emails.carol
$daveId = Get-UserId $r.Content $emails.dave
$eveId = Get-UserId $r.Content $emails.eve
$henryId = Get-UserId $r.Content $emails.henry
$frankId = Get-UserId $r.Content $emails.frank
$ginaId = Get-UserId $r.Content $emails.gina
$aliceId = Get-UserId $r.Content $emails.alice
Assert ($aliceId -gt 0 -and $bobId -gt 0 -and $carolId -gt 0 -and $daveId -gt 0 -and $eveId -gt 0 -and $henryId -gt 0 -and $frankId -gt 0 -and $ginaId -gt 0) "all rows expose selection ids" ""

Write-Host "--- toolbar: block, blocked user is kicked out, unblock"
$r = Post-Selection $alice "Block" @()
Assert ($r.Content -match "Select at least one user first") "action without selection shows an error message" ""

$r = Post-Selection $alice "Block" @($bobId, $carolId)
Assert ($r.Content -match "Blocked 2 users") "Block updates both selected users" ""
Assert ((Get-Row $r.Content $emails.bob) -match 'data-status="Blocked"' -and (Get-Row $r.Content $emails.carol) -match 'data-status="Blocked"') "rows show Blocked status after block" ""

$r = Get-Page $bob "/Users"
Assert ((Final-Url $r) -like "/Account/Login?reason=blocked*") "blocked user is redirected to login on next request" (Final-Url $r)
Assert ($r.Content -match "Your account is blocked, so you have been signed out") "blocked redirect explains what happened" ""

$bobBlocked = New-Session
$r = Login-User $bobBlocked $emails.bob "b"
Assert ($r.Content -match "Your account is blocked") "blocked user cannot sign in" ""

$r = Post-Selection $alice "Block" @($carolId)
Assert ($r.Content -match "already blocked") "blocking an already blocked user reports no change" ""

$r = Post-Selection $alice "Unblock" @($bobId, $aliceId)
Assert ($r.Content -match "Unblocked 1 user") "Unblock changes only the blocked user" ""
Assert ((Get-Row $r.Content $emails.bob) -match 'data-status="Unverified"') "unblocked unconfirmed user returns to Unverified" ""

$r = Login-User $bob $emails.bob "b"
Assert ((Final-Url $r) -like "/Users*") "unblocked user can sign in again" (Final-Url $r)

Write-Host "--- blocked user clicking the confirmation link stays blocked"
$r = Post-Selection $alice "Block" @($henryId)
Assert ($r.Content -match "Blocked 1 user") "henry blocked before confirming" ""
$r = Get-Page (New-Session) "/Account/ConfirmEmail?token=$henryToken"
Assert ($r.Content -match "stays blocked") "confirmation link does not unblock a blocked account" ""
$r = Login-User (New-Session) $emails.henry "h"
Assert ($r.Content -match "Your account is blocked") "blocked henry still cannot sign in" ""
$r = Post-Selection $alice "Unblock" @($henryId)
Assert ((Get-Row $r.Content $emails.henry) -match 'data-status="Active"') "unblocking after confirmation makes the user Active" ""

Write-Host "--- delete unverified"
$r = Post-Selection $alice "DeleteUnverified" @($frankId, $ginaId, $daveId)
Assert ($r.Content -match "Deleted 2 unverified users") "Delete unverified removes only unverified users" ""
Assert ((Get-Row $r.Content $emails.frank) -eq "" -and (Get-Row $r.Content $emails.carol) -match 'data-status="Blocked"') "unverified rows are gone, other rows stay" ""
Assert ((Get-Row $r.Content $emails.dave) -match 'data-status="Active"') "active user is not touched by Delete unverified" ""

$r = Register-User (New-Session) "Frank Again" $emails.frank "f2"
Assert ($r.Content -match "Account created") "deleted unverified user can register again" ""
$null = Wait-For-Email $emails.frank

Write-Host "--- delete user and forced sign-out"
$r = Login-User $eve $emails.eve "e"
Assert ((Final-Url $r) -like "/Users*") "eve signs in" ""
$r = Post-Selection $alice "Delete" @($eveId)
Assert ($r.Content -match "Deleted 1 user") "Delete removes the selected user" ""
Assert ((Get-Row $r.Content $emails.eve) -eq "") "deleted row is gone" ""

$r = Get-Page $eve "/Users"
Assert ((Final-Url $r) -like "/Account/Login?reason=deleted*") "deleted user is redirected to login on next request" (Final-Url $r)
Assert ($r.Content -match "no longer exists") "deleted redirect explains what happened" ""
$r = Login-User (New-Session) $emails.eve "e"
Assert ($r.Content -match "Invalid e-mail or password") "deleted user cannot sign in" ""
$r = Register-User (New-Session) "Eve Again" $emails.eve "e2"
Assert ($r.Content -match "Account created") "deleted user can register again" ""
$null = Wait-For-Email $emails.eve

Write-Host "--- blocking yourself and deleting yourself"
$r = Post-Selection $alice "Block" @($aliceId)
Assert ((Final-Url $r) -like "/Account/Login*") "blocking yourself redirects to login" (Final-Url $r)
Assert ($r.Content -match "Your account is blocked, so you have been signed out") "self-block message is shown" ""
$r = Get-Page $alice "/Users"
Assert ((Final-Url $r) -like "/Account/Login*") "self-blocked user session is gone" (Final-Url $r)
$r = Login-User (New-Session) $emails.alice "x"
Assert ($r.Content -match "Your account is blocked") "self-blocked user cannot sign in" ""

$r = Post-Selection $dave "Unblock" @($aliceId)
Assert ($r.Content -match "Unblocked 1 user") "another admin unblocks alice" ""
Assert ((Get-Row $r.Content $emails.alice) -match 'data-status="Active"') "unblocked confirmed user returns to Active" ""
$r = Login-User $alice $emails.alice "x"
Assert ((Final-Url $r) -like "/Users*") "alice can sign in again after unblock" ""

$r = Post-Selection $dave "Delete" @($daveId)
Assert ((Final-Url $r) -like "/Account/Login*") "deleting yourself redirects to login" (Final-Url $r)
Assert ($r.Content -match "Your account was deleted, so you have been signed out") "self-delete message is shown" ""
$r = Get-Page $dave "/Users"
Assert ((Final-Url $r) -like "/Account/Login*") "self-deleted user session is gone" (Final-Url $r)
$page = Get-Page $alice "/Users"
$frankId = Get-UserId $page.Content $emails.frank
$r = Post-Selection $alice "Delete" @($frankId)
Assert ($r.Content -match "Deleted 1 user") "cleanup delete works" ""

Write-Host "--- logout"
$page = Get-Page $alice "/Users"
$logoutToken = Get-Token $page.Content
$r = Post-Form $alice "/Account/Logout" @{ __RequestVerificationToken = $logoutToken }
Assert ((Final-Url $r) -like "/Account/Login*") "logout redirects to login" (Final-Url $r)
Assert ($r.Content -match "You have been signed out") "logout message is shown" ""
$r = Get-Page $alice "/Users"
Assert ((Final-Url $r) -like "/Account/Login*") "session is gone after logout" (Final-Url $r)

Write-Host ""
Write-Host ("result: {0}/{1} passed" -f ($script:total - $script:fail), $script:total)
if ($script:fail) { exit 1 }
