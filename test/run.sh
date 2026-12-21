#!/bin/bash
# Runs the update engine against the fake GitHub server.
export CPG_HOME=/tmp/cpg-home CPG_GITHUB_API=http://127.0.0.1:8765 CPG_CATALOG=http://127.0.0.1:8765/catalog.json
cd "$(dirname "$0")"
mcs -nowarn:1591 -define:NOUI -target:exe -out:../out/cli.exe -r:System.Web.Extensions.dll -r:System.IO.Compression.dll -r:System.IO.Compression.FileSystem.dll -r:System.Security.dll -resource:../catalog.json,catalog.json ../src/Core.cs ../src/Cli.cs ../src/Program.cs || exit 1
rm -rf /tmp/cpg-home /tmp/cpg-test; mkdir -p /tmp/cpg-test
python3 server.py & SP=$!; sleep 1
C="mono ../out/cli.exe --cli"
pass=0; fail=0
ok(){ if eval "$2"; then echo "PASS  $1"; pass=$((pass+1)); else echo "FAIL  $1"; fail=$((fail+1)); fi; }
sc(){ echo "$1" > /tmp/cpg-test/scenario.txt; }
APPS=/tmp/cpg-home/Apps

sc v1
$C list > /tmp/o1.txt 2>&1; cat /tmp/o1.txt
ok "catalog online, bad id dropped" "grep -q 'Catalog: online' /tmp/o1.txt && ! grep -q 'bad' /tmp/o1.txt"
ok "coming soon listed" "grep -q 'coming soon' /tmp/o1.txt"
$C install demo > /tmp/o2.txt 2>&1; cat /tmp/o2.txt | tail -2
ok "install v1 verified, exe found in wrapped zip" "grep -q 'v1.0.0 (SHA-256 verified)' /tmp/o2.txt && [ -f $APPS/demo/v1.0.0/Demo.exe ] && [ -f $APPS/demo/v1.0.0/data/readme.txt ]"
$C list > /tmp/o3.txt 2>&1
ok "list shows installed" "grep -E '^demo .*installed .*installed=v1.0.0' /tmp/o3.txt"
echo "playerdata" > $APPS/demo/v1.0.0/save.dat
$C update demo > /tmp/o4.txt 2>&1
ok "update when same -> no-op" "grep -q 'Already up to date' /tmp/o4.txt"

sc v2-baddigest
$C update demo > /tmp/o5.txt 2>&1; tail -1 /tmp/o5.txt
ok "bad digest rejected, old install kept" "grep -q 'SHA-256 check' /tmp/o5.txt && [ -f $APPS/demo/v1.0.0/Demo.exe ] && [ ! -d $APPS/demo/v1.1.0 ] && ! ls /tmp/cpg-home/Downloads | grep -q part && ! ls $APPS/demo | grep -q stage"

sc v2
$C update demo > /tmp/o6.txt 2>&1; tail -1 /tmp/o6.txt
ok "update to v1.1.0, old version removed" "grep -q 'v1.1.0' /tmp/o6.txt && [ -f $APPS/demo/v1.1.0/Demo.exe ] && [ ! -d $APPS/demo/v1.0.0 ]"
ok "preserve copied save.dat" "[ \"\$(cat $APPS/demo/v1.1.0/save.dat)\" = playerdata ]"
ok "new content is v11" "[ \"\$(cat $APPS/demo/v1.1.0/Demo.exe)\" = MZ-v11 ]"

sc v1
$C list > /tmp/o7.txt 2>&1
ok "release pulled back -> offers change (tag differs)" "grep -E '^demo .*update available' /tmp/o7.txt"

sc bad-digest-v1
$C install tool > /tmp/o8.txt 2>&1; tail -1 /tmp/o8.txt
ok "single exe asset installs, no wrapper needed" "[ -f $APPS/tool/2.5/tool.exe ]"
$C install sums > /tmp/o9.txt 2>&1; tail -1 /tmp/o9.txt
ok "checksum from .sha256 file verified" "grep -q 'SHA-256 verified' /tmp/o9.txt"
$C install evil > /tmp/o10.txt 2>&1; tail -1 /tmp/o10.txt
ok "zip-slip rejected" "grep -q 'unsafe path' /tmp/o10.txt && [ ! -f /tmp/cpg-home/Apps/evil/escape.txt ] && [ ! -f /tmp/cpg-home/Apps/escape.txt ] && [ ! -d $APPS/evil/v1 ]"
$C install man > /tmp/o11.txt 2>&1; tail -1 /tmp/o11.txt
ok "manifest source installs + verifies" "grep -q 'SHA-256 verified' /tmp/o11.txt && [ -f $APPS/man/2.0.0/App.exe ]"

sc v1
$C install demo >/dev/null 2>&1   # bad-digest scenario only flips digest on demo zip bytes; here v1 digest ok? 
: > /tmp/cpg-test/requests.log
$C list >/dev/null 2>&1; $C list >/dev/null 2>&1
ok "ETag sent on repeat checks (304 path)" "grep -q 'INM=\"' /tmp/cpg-test/requests.log"

sc ratelimit
$C list > /tmp/o12.txt 2>&1
ok "rate limit: message + cached info still shown" "grep -q 'rate limit' /tmp/o12.txt && grep -E '^demo ' /tmp/o12.txt | grep -q 'latest=v1'"

$C self-check > /tmp/o13.txt 2>&1; cat /tmp/o13.txt | tail -1
sc v1
ok "launcher self-check sees v9.0.0" "grep -q 'latest v9.0.0 -> update available' /tmp/o13.txt"

$C uninstall tool >/dev/null 2>&1
ok "uninstall removes folder + state" "[ ! -d $APPS/tool ] && ! grep -q '\"id\":\"tool\"' /tmp/cpg-home/Launcher/state.json"

# token: installs through the API asset URL (private-repo path), including its redirect
sc v1
python3 - <<'PY'
import json,base64
f='/tmp/cpg-home/Launcher/settings.json'
d=json.load(open(f)) if __import__('os').path.exists(f) else {}
d['token']='plain:'+base64.b64encode(b'secret').decode()
json.dump(d,open(f,'w'))
PY
: > /tmp/cpg-test/requests.log
$C install tool > /tmp/o15.txt 2>&1; tail -1 /tmp/o15.txt
ok "token install via api asset url works" "grep -q 'api/asset/tool.exe' /tmp/cpg-test/requests.log && grep -q 'AUTH=Bearer secret' /tmp/cpg-test/requests.log && [ -f $APPS/tool/2.5/tool.exe ]"

# offline catalog falls back to saved copy
export CPG_CATALOG=http://127.0.0.1:1/none.json
$C list > /tmp/o14.txt 2>&1
ok "offline catalog -> saved copy used" "grep -q 'Catalog: saved' /tmp/o14.txt && grep -q 'Demo Game' /tmp/o14.txt"

kill $SP 2>/dev/null
echo "== $pass passed, $fail failed"
