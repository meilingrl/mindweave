#!/usr/bin/env python3
"""Checks of the test scripts themselves (docs/design/testing.md).

    scripts/script-checks.py

Test names, class names and failure messages hold Chinese. Windows gives a Python whose output is redirected the
ANSI code page (cp1252 on CI), which cannot write it, and decodes a child's output with the same code page. These
checks run test-shards.py, test-timings.py and perf-baseline.py with that code page forced on their output and with
Chinese in everything they read, and fail if a script stops, loses text or passes a damaged class name on.

The output side fails on every system without the fix. The reading side (the class list) can only fail on Windows,
where the code page is real; CI runs these checks there.

On macOS they also run daily.sh (not in the source package) in a throw-away repository with made-up builds and data.
Every folder it uses is a temporary one, and its call that tells Launch Services about a bundle is taken out. They run
release.sh the same way: its refusals before building, and its check of a made-up release. Nothing is built.
"""
import json
import os
import plistlib
import re
import subprocess
import sys
import tempfile
import unittest

SCRIPTS = os.path.dirname(os.path.abspath(__file__))
CLASS = "Mindweave.Desktop.Tests.测试页Tests"
TEST = f'{CLASS}.Nothing_is_cut(language: "中文")'
MESSAGE = "“工作区” 被截断: 期望 120, 实际 96"

# Stands in for the xUnit runner: lists one class, then fails one test of it. It writes UTF-8 as the runner does,
# and says so if the class name it is asked to run is not the one it listed.
FAKE_RUNNER = f'''
import sys
out = lambda text: sys.stdout.buffer.write((text + "\\n").encode("utf-8"))
if "-list" in sys.argv:
    out("xUnit.net banner")
    out({CLASS!r})
    sys.exit(0)
if {CLASS!r} not in sys.argv:
    out("CLASS NAME DAMAGED")
    sys.exit(3)
out("    " + {TEST!r} + " [FAIL]")
out("      " + {MESSAGE!r})
out("  Mindweave.Desktop.Tests  Total: 1, Errors: 0, Failed: 1, Skipped: 0, Not Run: 0, Time: 0.1s")
sys.exit(1)
'''

HUNG_TEST = f"{CLASS}.等待永不结束"

# Stands in for the xUnit runner's verbose reporter with one test that never ends: it starts it (half a line at a time),
# finishes one other test, then waits for ever. The script must name it and end the process. With SLOW_BUT_MOVING in its
# arguments the long test ends after 4 s while another test finishes every half second: a shard that is only slow, which
# must be left alone.
HANGING_RUNNER = f'''
import sys, time
out = lambda text: (sys.stdout.buffer.write(text.encode("utf-8")), sys.stdout.flush())
if "-list" in sys.argv:
    out({CLASS!r} + "\\n")
    sys.exit(0)
if "-reporter" not in sys.argv or sys.argv[sys.argv.index("-reporter") + 1] != "verbose":
    out("NO VERBOSE REPORTER\\n")
    sys.exit(3)
out("    " + {HUNG_TEST!r}[:20])
time.sleep(0.5)
out({HUNG_TEST!r}[20:] + " [STARTING]\\n")
out("    " + {TEST!r} + " [STARTING]\\n")
out("    " + {TEST!r} + " [FINISHED] Time: 0.1s\\n")
if "SLOW_BUT_MOVING" in sys.argv:
    for n in range(8):
        time.sleep(0.5)
        out(f"    {CLASS}.其他测试{{n}} [STARTING]\\n")
        out(f"    {CLASS}.其他测试{{n}} [FINISHED] Time: 0.5s\\n")
    out("    " + {HUNG_TEST!r} + " [FINISHED] Time: 4.5s\\n")
    out("  Mindweave.Desktop.Tests  Total: 10, Errors: 0, Failed: 0, Skipped: 0, Not Run: 0, Time: 4.5s\\n")
    sys.exit(0)
time.sleep(3600)
'''

# Runs test-shards.py with the fake runner in place of `dotnet DLL`, and a stand-in for the stack tool that names the
# process it was given.
SHARDS_DRIVER = '''
import importlib.util, sys
spec = importlib.util.spec_from_file_location("test_shards", sys.argv[1])
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)
fake = sys.argv[2]
module.runner = lambda dll: [sys.executable, fake]
module.stack_command = lambda pid: [sys.executable, "-c", f"print('STACKS OF {pid}')"]
sys.argv = [sys.argv[1], *sys.argv[3:]]
module.main()
'''

TRX = f'''<?xml version="1.0" encoding="utf-8"?>
<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
  <Results>
    <UnitTestResult testId="1" testName={TEST!r} duration="00:00:04.5000000" outcome="Passed" />
  </Results>
  <TestDefinitions>
    <UnitTest id="1" name="t"><TestMethod className="{CLASS}" name="t" /></UnitTest>
  </TestDefinitions>
</TestRun>
'''.replace("'", "&apos;").replace('testName=&apos;', "testName='").replace(")&apos; duration", ")' duration")


def run(command, cwd, **extra_env):
    """Runs a script as Windows CI does: output redirected, in a code page that cannot hold Chinese."""
    env = dict(os.environ, PYTHONIOENCODING="cp1252", PYTHONUTF8="0", **extra_env)
    done = subprocess.run(command, cwd=cwd, env=env, capture_output=True)
    return done.returncode, done.stdout.decode("utf-8", errors="replace"), done.stderr.decode("utf-8", errors="replace")


class ChineseTextTests(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.addCleanup(self.dir.cleanup)

    def path(self, name, text=None):
        path = os.path.join(self.dir.name, name)
        if text is not None:
            with open(path, "w", encoding="utf-8") as f:
                f.write(text)
        return path

    def test_a_failing_shard_with_chinese_text_is_reported_whole(self):
        fake = self.path("fake_runner.py", FAKE_RUNNER)
        driver = self.path("driver.py", SHARDS_DRIVER)
        code, out, err = run(
            [sys.executable, driver, os.path.join(SCRIPTS, "test-shards.py"), fake,
             "run", self.path("Fake.dll"), "--shards", "2", "--results", self.path("results")],
            self.dir.name)
        self.assertEqual(1, code, f"a failed shard is exit code 1, not a crash\n{out}\n{err}")
        self.assertNotIn("Traceback", err)
        self.assertNotIn("CLASS NAME DAMAGED", out)
        self.assertIn(TEST + " [FAIL]", out, err)
        self.assertIn(MESSAGE, out)
        self.assertIn("log: ", out)
        self.assertIn("test-shards: 1 shards in", out)
        self.assertIn("1 failed", out)

    def test_a_hanging_test_is_named_and_its_shard_ended(self):
        code, out, err = self.run_hanging()
        self.assertEqual(1, code, f"a hung shard fails\n{out}\n{err}")
        self.assertNotIn("Traceback", err)
        self.assertNotIn("NO VERBOSE REPORTER", out)
        self.assertIn("no test finished for 2 s; the shard was ended", out)
        self.assertIn(f"HUNG: {HUNG_TEST} (running for", out)
        self.assertNotIn(f"HUNG: {TEST}", out)
        self.assertIn("FAILED", out)
        # The log's end, with the test that finished last, the stacks taken before the kill, and a copy that outlives the run.
        self.assertIn("HUNG: the log's last 40 lines:", out)
        self.assertIn(f"        {TEST} [FINISHED]", out)
        stacks = self.path(os.path.join("results", "shard-0.stacks.txt"))
        self.assertIn(f"stacks: {stacks}", out)
        with open(stacks, encoding="utf-8") as f:
            self.assertRegex(f.read(), r"^STACKS OF \d+$")
        kept = re.search(r"kept: (.+)", out).group(1).strip()
        self.assertTrue(kept.startswith(self.path("mindweave-hung-shards")), kept)
        self.assertEqual(["shard-0.log", "shard-0.stacks.txt"], sorted(os.listdir(kept)))

    def test_a_slow_shard_whose_tests_still_finish_is_left_alone(self):
        code, out, err = self.run_hanging("SLOW_BUT_MOVING")
        self.assertEqual(0, code, f"a slow shard passes\n{out}\n{err}")
        self.assertNotIn("HUNG", out)
        self.assertIn("passed", out)

    def run_hanging(self, *runner_args):
        fake = self.path("fake_runner.py", HANGING_RUNNER)
        driver = self.path("driver.py", SHARDS_DRIVER)
        return run(
            [sys.executable, driver, os.path.join(SCRIPTS, "test-shards.py"), fake,
             "run", self.path("Fake.dll"), "--shards", "1", "--hang", "2", "--results", self.path("results"), "--", *runner_args],
            self.dir.name, TMPDIR=self.dir.name)

    def test_timings_with_chinese_test_names_are_listed_whole(self):
        os.mkdir(self.path("trx"))
        self.path(os.path.join("trx", "one.trx"), TRX)
        code, out, err = run(
            [sys.executable, os.path.join(SCRIPTS, "test-timings.py"), self.path("trx"), "--github"], self.dir.name)
        self.assertEqual(0, code, f"{out}\n{err}")
        self.assertNotIn("Traceback", err)
        self.assertIn(f"4.50 s  {TEST}", out)
        self.assertIn(f"::warning title=Slow test::{TEST} took 4.5 s", out)
        self.assertIn(CLASS, out)

    def test_a_message_that_ends_the_script_keeps_its_chinese(self):
        code, out, err = run(
            [sys.executable, os.path.join(SCRIPTS, "test-shards.py"), "record", self.path("没有结果"),
             "--assembly", "Mindweave.Desktop.Tests", "--out", self.path("out.json")],
            self.dir.name)
        self.assertEqual(1, code)
        self.assertNotIn("Traceback", err)
        self.assertIn("没有结果", err)


CI = os.path.join(os.path.dirname(SCRIPTS), ".github", "workflows", "ci.yml")


@unittest.skipUnless(os.path.exists(CI), "the workflow is not in the source package")
class CiShardTests(unittest.TestCase):
    """Health check finding P6-5: ci.yml writes the number of desktop shards twice. Raising only DESKTOP_SHARDS
    leaves the classes of the shards no `part` names unrun on every machine, with every job green. So does a shard
    count the desktop step does not take from DESKTOP_SHARDS, or a part one system leaves out (review of U40)."""

    def setUp(self):
        with open(CI, encoding="utf-8") as f:
            # Without comments, which in YAML start a line or follow a space.
            self.code = re.sub(r"(^|[ \t])#.*", "", f.read(), flags=re.M)

    def test_the_desktop_parts_are_exactly_the_shards_the_workflow_counts(self):
        # Set once: an env of the step, or a shell assignment, would override the job's env.
        shards = re.findall(r"\bDESKTOP_SHARDS[ \t]*[:=](.*)", self.code)
        self.assertEqual(1, len(shards), "ci.yml must set DESKTOP_SHARDS in exactly one place")
        number = re.fullmatch(r"""[ \t]*(["']?)(\d+)\1[ \t]*""", shards[0])
        self.assertIsNotNone(number, f"DESKTOP_SHARDS in ci.yml is not a plain number: {shards[0].strip()}")
        parts = re.search(r"^\s*part:\s*\[([^\]]*)\]", self.code, re.M)
        self.assertIsNotNone(parts, "no part list in ci.yml")
        desktop = [part.strip() for part in parts.group(1).split(",") if part.strip().startswith("desktop-")]
        expected = [f"desktop-{n}" for n in range(int(number.group(2)))]
        self.assertEqual(expected, desktop, "the desktop parts of the matrix and DESKTOP_SHARDS in ci.yml disagree")
        # Part desktop-n runs shard n of DESKTOP_SHARDS; a number written in the step would be a third copy.
        self.assertEqual(['"$DESKTOP_SHARDS"'], re.findall(r"--shards[= \t]+(\S+)", self.code),
                         'the desktop step must pass --shards "$DESKTOP_SHARDS", once')
        self.assertEqual(['"${part#desktop-}"'], re.findall(r"--only[= \t]+(\S+)", self.code),
                         'the desktop step must pass --only "${part#desktop-}", once')

    def test_every_system_runs_every_desktop_part(self):
        # A matrix include or exclude, or a condition, that names one desktop part can leave it unrun on a system.
        named = [line.strip() for line in self.code.splitlines()
                 if re.search(r"desktop-\d", line) and not re.match(r"\s*part:\s*\[", line)]
        self.assertEqual([], named, "ci.yml names a desktop part outside the part list: each system must run them all")


class PerfBaselineTests(unittest.TestCase):
    """Health check finding P6-3: on a machine with a baseline, a case the run did not compare with it (a baseline case
    renamed, skipped or dropped, or a measured case with no entry) was only printed, and compare stayed green. The
    script runs as on Windows CI, whose code page cannot write the Chinese case names (review of U38)."""

    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.addCleanup(self.dir.cleanup)
        os.makedirs(os.path.join(self.dir.name, "scripts"))
        os.makedirs(os.path.join(self.dir.name, "tests", "perf-baselines"))
        with open(os.path.join(SCRIPTS, "perf-baseline.py"), encoding="utf-8") as f:
            script = f.read()
        self.script = os.path.join(self.dir.name, "scripts", "perf-baseline.py")
        with open(self.script, "w", encoding="utf-8") as f:
            f.write(script)
        cases = {"打开: 一": {"ms": 10.0, "moment": "Opening"}, "打开: 二": {"ms": 10.0, "moment": "Opening"}}
        with open(os.path.join(self.dir.name, "tests", "perf-baselines", "mac.json"), "w", encoding="utf-8") as f:
            json.dump({"machine": "mac", "cases": cases}, f, ensure_ascii=False)

    def compare(self, machine, *results):
        path = os.path.join(self.dir.name, "results.jsonl")
        with open(path, "w", encoding="utf-8") as f:
            f.writelines(json.dumps({"case": name, "ms": 10.0, "moment": "Opening"}, ensure_ascii=False) + "\n" for name in results)
        code, out, err = run([sys.executable, self.script, "compare", path], self.dir.name,
                             MINDWEAVE_PERF_MACHINE=machine, GITHUB_STEP_SUMMARY="")
        return code, out + err

    def test_a_case_left_uncompared_with_the_baseline_fails(self):
        code, out = self.compare("mac", "打开: 一", "打开: 二")
        self.assertEqual(0, code, f"every case compared and none slower passes\n{out}")
        code, out = self.compare("mac", "打开: 一")
        self.assertNotEqual(0, code, f"a baseline case that was not measured fails\n{out}")
        self.assertNotEqual(2, code, f"and is not measured again as a slowdown would be\n{out}")
        self.assertIn("打开: 二", out)
        code, out = self.compare("mac", "打开: 一", "打开: 二", "打开: 三")
        self.assertNotEqual(0, code, f"a measured case with no entry in the baseline fails\n{out}")
        self.assertEqual(0, self.compare("runner", "打开: 一")[0], "with no baseline for the machine only the classes apply")


MIGRATIONS = """
    Migration.Sql(1, "one", "SELECT 1;"),
"""


@unittest.skipUnless(sys.platform == "darwin" and os.path.exists(os.path.join(SCRIPTS, "daily.sh")), "daily.sh is for macOS only")
class DailyBuildTests(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.addCleanup(self.dir.cleanup)
        self.repo = self.path("repo")
        with open(os.path.join(SCRIPTS, "daily.sh"), encoding="utf-8") as f:
            script = re.sub(r'^LSREGISTER=.*$', 'LSREGISTER="/usr/bin/true"', f.read(), flags=re.M)
        self.assertIn('LSREGISTER="/usr/bin/true"', script)
        self.write("repo/scripts/daily.sh", script)
        self.write("repo/src/Mindweave.Infrastructure/Sqlite/Migrations/SchemaMigrations.cs", MIGRATIONS)
        # Nothing of the repository the checks run in (git sets GIT_DIR for hooks and rebase --exec) reaches the made-up one.
        own = {name: value for name, value in os.environ.items() if not name.startswith("GIT_")}
        self.env = dict(
            own, MINDWEAVE_DAILY_HOME=self.path("builds"), MINDWEAVE_DAILY_APP=self.path("Mindweave.app"),
            MINDWEAVE_DAILY_BACKUP_DIR=self.path("backups"), MINDWEAVE_DAILY_DATA=self.path("data"), TMPDIR=self.path("tmp"),
            # A keychain that does not exist: the made-up builds are never signed with the owner's certificate.
            MINDWEAVE_SIGNING_KEYCHAIN=self.path("no.keychain-db"),
            MINDWEAVE_TRIAL_APP=self.path("Mindweave Trial.app"))
        os.makedirs(self.path("tmp"))
        self.git("init", "-q", "-b", "main")
        self.first = self.commit("1.0.0")
        self.second = self.commit("2.0.0")

    def path(self, *parts):
        return os.path.join(self.dir.name, *parts)

    def write(self, name, text, executable=False):
        path = self.path(*name.split("/"))
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "w", encoding="utf-8") as f:
            f.write(text)
        if executable:
            os.chmod(path, 0o755)
        return path

    def git(self, *arguments):
        command = ["git", "-c", "user.name=t", "-c", "user.email=t@example.invalid", "-c", "commit.gpgsign=false", *arguments]
        return subprocess.run(command, cwd=self.repo, env=self.env, check=True, capture_output=True, text=True).stdout.strip()

    def commit(self, version):
        self.write("repo/Directory.Build.props", f"<Project><PropertyGroup><Version>{version}</Version></PropertyGroup></Project>")
        self.git("add", "-A")
        self.git("commit", "-q", "-m", version)
        return self.git("rev-parse", "HEAD")

    def release(self, name, commit, schema=1):
        """A made-up build whose program lists the data it was given."""
        folder = f"builds/releases/{name}"
        self.write(f"{folder}/Mindweave", f'#!/bin/sh\ncd "$MINDWEAVE_DATA_DIR" && find . -type f | sort > "{self.path("seen")}"\n', executable=True)
        self.write(f"{folder}/release.txt", f"commit={commit}\nsubject=t\nschema={schema}\n")
        return f"releases/{name}"

    def daily(self, *arguments):
        done = subprocess.run(["bash", os.path.join(self.repo, "scripts", "daily.sh"), *arguments], cwd=self.repo, env=self.env, capture_output=True, text=True)
        self.assertEqual(0, done.returncode, done.stdout + done.stderr)
        return done.stdout

    def version(self):
        with open(self.path("Mindweave.app", "Contents", "Info.plist"), "rb") as f:
            return plistlib.load(f)["CFBundleShortVersionString"]

    def test_the_launcher_has_the_version_of_its_build_not_of_the_working_tree(self):
        os.symlink(self.release("old", self.first), self.path("builds", "previous"))
        os.symlink(self.release("new", self.second), self.path("builds", "current"))
        self.write("repo/Directory.Build.props", "<Project><PropertyGroup><Version>9.9.9</Version></PropertyGroup></Project>")
        # Without the local certificate the bundle is signed ad hoc, and the script says what that costs.
        self.assertIn("ad hoc (no local certificate", self.daily("app"))
        self.assertEqual("2.0.0", self.version())
        self.daily("rollback")
        self.assertEqual("1.0.0", self.version())

    def test_rollback_after_an_upgrade_goes_to_the_older_build_and_names_its_way_back(self):
        # Health check 0.7 P1-3: the newer build's restore upgrades a restored backup again, so rollback cannot wait for
        # the data to be older. The older build does not write to newer data; its own page restores the backup.
        os.symlink(self.release("old", self.first, schema=1), self.path("builds", "previous"))
        os.symlink(self.release("new", self.second, schema=2), self.path("builds", "current"))
        self.daily("app")
        os.makedirs(self.path("data"), exist_ok=True)
        subprocess.run(["sqlite3", self.path("data", "mindweave.db"), "PRAGMA user_version=2; CREATE TABLE t (x);"], check=True)
        said = self.daily("rollback")
        self.assertEqual("1.0.0", self.version())
        self.assertIn("数据来自更新版本的 Mindweave", said)
        self.assertIn("scripts/daily.sh rollback", said)
        self.daily("rollback")
        self.assertEqual("2.0.0", self.version())

    def test_the_launcher_shows_the_icon_its_build_brings(self):
        os.symlink(self.release("old", self.first), self.path("builds", "previous"))
        os.symlink(self.release("new", self.second), self.path("builds", "current"))
        self.write("builds/releases/new/Mindweave.icns", "icon")
        self.daily("app")
        with open(self.path("Mindweave.app", "Contents", "Info.plist"), "rb") as f:
            self.assertEqual("Mindweave", plistlib.load(f)["CFBundleIconFile"])
        self.assertTrue(os.path.exists(self.path("Mindweave.app", "Contents", "Resources", "Mindweave.icns")))
        # A build from before the icon has none, and the bundle says so instead of pointing at a missing file.
        self.daily("rollback")
        with open(self.path("Mindweave.app", "Contents", "Info.plist"), "rb") as f:
            self.assertNotIn("CFBundleIconFile", plistlib.load(f))
        self.assertFalse(os.path.exists(self.path("Mindweave.app", "Contents", "Resources", "Mindweave.icns")))

    def test_a_trial_runs_on_a_copy_of_everything_the_app_reads(self):
        os.symlink(self.release("new", self.second), self.path("builds", "current"))
        self.daily("app")
        self.write("data/language", "zh-Hans")
        self.write("data/resources/ab/abcd", "an original")
        self.write("data/logs/app.log", "a log")
        subprocess.run(["sqlite3", self.path("data", "mindweave.db"), "PRAGMA user_version=1; CREATE TABLE t (x);"], check=True)
        self.daily("trial", "current")
        with open(self.path("seen"), encoding="utf-8") as f:
            self.assertEqual(["./language", "./mindweave.db", "./resources/ab/abcd"], f.read().split())
        self.assertTrue(os.path.exists(self.path("data", "resources", "ab", "abcd")))

    def test_a_backup_keeps_the_attachment_originals_beside_the_database_copies(self):
        self.write("data/resources/ab/abcd", "an original")
        self.write("data/resources/tmp/half", "an unfinished write")
        subprocess.run(["sqlite3", self.path("data", "mindweave.db"), "PRAGMA user_version=1; CREATE TABLE t (x);"], check=True)
        self.daily("backup")
        with open(self.path("backups", "resources", "ab", "abcd"), encoding="utf-8") as f:
            self.assertEqual("an original", f.read())
        self.assertFalse(os.path.exists(self.path("backups", "resources", "tmp")))

    def test_a_trial_without_attachments_or_a_chosen_language_runs_too(self):
        os.symlink(self.release("new", self.second), self.path("builds", "current"))
        self.daily("app")
        os.makedirs(self.path("data"))
        subprocess.run(["sqlite3", self.path("data", "mindweave.db"), "PRAGMA user_version=1; CREATE TABLE t (x);"], check=True)
        self.daily("trial", "current")
        with open(self.path("seen"), encoding="utf-8") as f:
            self.assertEqual(["./mindweave.db"], f.read().split())


# Stands in for ssh: notes each call; the PowerShell clean-up fails as when a running test host holds a file.
FAKE_SSH = """#!/bin/sh
echo call >> "$FAKE_SSH_LOG"
case "$*" in
  *-EncodedCommand*) echo "Remove-Item: the file is in use" >&2; exit 1 ;;
esac
cat > /dev/null
exit 0
"""


@unittest.skipUnless(sys.platform == "darwin", "windows.sh is driven from macOS")
class WindowsSyncTests(unittest.TestCase):
    """Low finding repo-scripts-7: a sync whose remote clean-up fails stops there and says so, without sending again."""

    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.addCleanup(self.dir.cleanup)
        self.repo = os.path.join(self.dir.name, "repo")
        os.makedirs(os.path.join(self.repo, "scripts"))
        with open(os.path.join(SCRIPTS, "windows.sh"), encoding="utf-8") as f:
            script = f.read()
        with open(os.path.join(self.repo, "scripts", "windows.sh"), "w", encoding="utf-8") as f:
            f.write(script)
        with open(os.path.join(self.repo, "a.txt"), "w", encoding="utf-8") as f:
            f.write("a")
        bin_dir = os.path.join(self.dir.name, "bin")
        os.makedirs(bin_dir)
        with open(os.path.join(bin_dir, "ssh"), "w", encoding="utf-8") as f:
            f.write(FAKE_SSH)
        os.chmod(os.path.join(bin_dir, "ssh"), 0o755)
        self.log = os.path.join(self.dir.name, "ssh.log")
        own = {name: value for name, value in os.environ.items() if not name.startswith("GIT_")}
        self.env = dict(own, PATH=bin_dir + os.pathsep + own["PATH"], FAKE_SSH_LOG=self.log,
                        MINDWEAVE_WIN_LAN_HOST="", MINDWEAVE_WIN_SOCKS="", MINDWEAVE_WIN_HOST="fake")
        subprocess.run(["git", "init", "-q"], cwd=self.repo, env=self.env, check=True)

    def test_a_failed_clean_up_stops_the_sync_and_names_itself(self):
        done = subprocess.run(["bash", "scripts/windows.sh", "sync"], cwd=self.repo, env=self.env, capture_output=True, text=True, timeout=60)
        self.assertEqual(1, done.returncode, done.stdout + done.stderr)
        self.assertIn("could not clear", done.stderr)
        with open(self.log, encoding="utf-8") as f:
            self.assertEqual(1, len(f.read().split()), "the clean-up is not followed by a transfer or sent again")


# Stands in for ssh in mailbox.sh: fails every call with the exit code in FAKE_SSH_EXIT.
FAKE_SSH_FAILING = """#!/bin/sh
echo call >> "$FAKE_SSH_LOG"
echo "fake ssh failed" >&2
exit "$FAKE_SSH_EXIT"
"""


@unittest.skipUnless(sys.platform == "darwin", "mailbox.sh is driven from macOS")
class MailboxWaitTests(unittest.TestCase):
    """Low finding repo-scripts-8: a wait whose checks fail never reports "no reply yet"."""

    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.addCleanup(self.dir.cleanup)
        self.repo = os.path.join(self.dir.name, "repo")
        os.makedirs(os.path.join(self.repo, "scripts"))
        with open(os.path.join(SCRIPTS, "mailbox.sh"), encoding="utf-8") as f:
            script = f.read()
        with open(os.path.join(self.repo, "scripts", "mailbox.sh"), "w", encoding="utf-8") as f:
            f.write(script)
        bin_dir = os.path.join(self.dir.name, "bin")
        os.makedirs(bin_dir)
        with open(os.path.join(bin_dir, "ssh"), "w", encoding="utf-8") as f:
            f.write(FAKE_SSH_FAILING)
        os.chmod(os.path.join(bin_dir, "ssh"), 0o755)
        self.log = os.path.join(self.dir.name, "ssh.log")
        own = {name: value for name, value in os.environ.items() if not name.startswith("GIT_")}
        self.env = dict(own, PATH=bin_dir + os.pathsep + own["PATH"], FAKE_SSH_LOG=self.log, MINDWEAVE_WIN_SOCKS="", MINDWEAVE_WIN_HOST="fake")
        subprocess.run(["git", "init", "-q"], cwd=self.repo, env=self.env, check=True)

    def wait(self, ssh_exit, seconds):
        env = dict(self.env, FAKE_SSH_EXIT=str(ssh_exit))
        return subprocess.run(["bash", "scripts/mailbox.sh", "wait", "20261206-120000-m-task", str(seconds)],
                              cwd=self.repo, env=env, capture_output=True, text=True, timeout=120)

    def test_an_error_on_windows_ends_the_wait_at_once(self):
        done = self.wait(1, 3600)
        self.assertEqual(3, done.returncode, done.stderr)
        self.assertIn("could not be read", done.stderr)

    def test_an_unreachable_machine_is_named_at_the_deadline(self):
        done = self.wait(255, 0)
        self.assertEqual(4, done.returncode, done.stderr)
        self.assertIn("unreachable since", done.stderr)


# Stands in for dotnet in release.sh: notes that it was called and fails, so a check that reaches a build says so.
FAKE_DOTNET = """#!/bin/sh
echo "$*" >> "$FAKE_DOTNET_LOG"
exit 1
"""

RELEASE_ID = "io.github.meilingrl.mindweave"
STAMP = b"\x00MindweaveChannel\x07release\x00"
RUNTIME_CONFIG = '{"runtimeOptions": {"includedFrameworks": [{"name": "Microsoft.NETCore.App", "version": "10.0.13"}]}}'
FRAMEWORK_CONFIG = '{"runtimeOptions": {"framework": {"name": "Microsoft.NETCore.App", "version": "10.0.0"}}}'


def windows_program(machine=0x8664, subsystem=2):
    """The headers of a Windows program as far as the check reads them: the PE header at 0x40, then the optional header."""
    head = bytearray(0x40 + 24 + 240)
    head[0:2] = b"MZ"
    head[0x3C:0x40] = (0x40).to_bytes(4, "little")
    head[0x40:0x44] = b"PE\0\0"
    head[0x44:0x46] = machine.to_bytes(2, "little")
    head[0x58:0x5A] = (0x20B).to_bytes(2, "little")
    head[0x58 + 68:0x58 + 70] = subsystem.to_bytes(2, "little")
    return bytes(head)


@unittest.skipUnless(sys.platform == "darwin", "release.sh runs on macOS only")
class ReleaseScriptTests(unittest.TestCase):
    """scripts/release.sh in a throw-away repository: what it refuses before building, and its check of a made-up release.
    Nothing is built and no keychain is read: the signing keychain it is given does not exist."""

    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.addCleanup(self.dir.cleanup)
        self.repo = self.path("repo")
        with open(os.path.join(SCRIPTS, "release.sh"), encoding="utf-8") as f:
            self.write("repo/scripts/release.sh", f.read())
        self.write("repo/Directory.Build.props", "<Project><PropertyGroup><Version>1.2.3</Version></PropertyGroup></Project>")
        self.write("repo/.gitignore", "artifacts/\n")
        self.write("bin/dotnet", FAKE_DOTNET, executable=True)
        self.dotnet_log = self.path("dotnet.log")
        own = {name: value for name, value in os.environ.items() if not name.startswith("GIT_")}
        self.env = dict(own, PATH=self.path("bin") + os.pathsep + own["PATH"], FAKE_DOTNET_LOG=self.dotnet_log,
                        TMPDIR=self.path("tmp"), MINDWEAVE_RELEASE_SIGNING_KEYCHAIN=self.path("no.keychain-db"))
        os.makedirs(self.path("tmp"))
        self.git("init", "-q", "-b", "main")
        self.git("add", "-A")
        self.git("commit", "-q", "-m", "1.2.3")

    def path(self, *parts):
        return os.path.join(self.dir.name, *parts)

    def write(self, name, content, executable=False):
        path = self.path(*name.split("/"))
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "wb") as f:
            f.write(content if isinstance(content, bytes) else content.encode("utf-8"))
        if executable:
            os.chmod(path, 0o755)
        return path

    def git(self, *arguments):
        command = ["git", "-c", "user.name=t", "-c", "user.email=t@example.invalid", "-c", "commit.gpgsign=false",
                   "-c", "tag.gpgsign=false", *arguments]
        return subprocess.run(command, cwd=self.repo, env=self.env, check=True, capture_output=True, text=True).stdout.strip()

    def release(self, *arguments):
        return subprocess.run(["bash", os.path.join(self.repo, "scripts", "release.sh"), *arguments], cwd=self.repo,
                              env=self.env, capture_output=True, text=True, timeout=120)

    def assert_refused(self, done, words):
        self.assertEqual(1, done.returncode, done.stdout + done.stderr)
        self.assertIn(words, done.stderr)
        self.assertFalse(os.path.exists(self.dotnet_log), "nothing is built after a refusal")
        self.assertFalse(os.path.exists(self.path("repo", "artifacts")), "nothing is written after a refusal")

    def test_without_a_command_it_shows_its_use(self):
        done = self.release()
        self.assertEqual(64, done.returncode)
        self.assertIn("scripts/release.sh build", done.stdout)

    def test_an_unknown_argument_is_refused(self):
        self.assert_refused(self.release("build", "--notarize"), "unknown argument --notarize")

    def test_a_tree_with_changes_or_untracked_files_is_refused(self):
        self.write("repo/Directory.Build.props", "<Project><PropertyGroup><Version>1.2.4</Version></PropertyGroup></Project>")
        self.assert_refused(self.release("build", "--version", "1.2.4"), "not clean")
        self.git("checkout", "--", "Directory.Build.props")
        self.write("repo/notes.txt", "untracked")
        self.assert_refused(self.release("build", "--version", "1.2.3", "--unsigned"), "not clean")

    def test_a_release_is_built_only_from_the_tagged_commit(self):
        self.assert_refused(self.release("build"), "a release is built only from that commit")
        self.git("tag", "v1.2.3")
        self.assert_refused(self.release("build", "--version", "1.2.3"), "--version is for a trial (--unsigned) only")

    def test_an_untagged_trial_needs_its_version_named(self):
        self.assert_refused(self.release("build", "--unsigned"), "pass --version 1.2.3 to try it untagged")
        self.assert_refused(self.release("build", "--unsigned", "--version", "1.2.4"), "does not match Directory.Build.props (1.2.3)")

    def test_a_missing_certificate_stops_before_building_and_says_how_to_make_it(self):
        self.git("tag", "v1.2.3")
        self.assert_refused(self.release("build"), "scripts/release.sh signing")

    def test_a_recorded_certificate_missing_from_the_keychain_is_never_made_again(self):
        fingerprint = "# made-up\n" + "AB" * 20 + "\n"
        self.write("repo/scripts/release-signing.sha1", fingerprint)
        self.git("add", "-A")
        self.git("commit", "-q", "-m", "fingerprint")
        self.git("tag", "v1.2.3")
        self.assert_refused(self.release("build"), "Import its backup")
        self.assert_refused(self.release("signing"), "nothing created")
        with open(self.path("repo", "scripts", "release-signing.sha1"), encoding="utf-8") as f:
            self.assertEqual(fingerprint, f.read())

    def made_up(self, unsigned=True, bundle_id=RELEASE_ID, windows_extra=None, commit="a" * 40, library=b"",
                windows_config=RUNTIME_CONFIG):
        """A made-up release as build leaves it: an arm64 program in a bundle signed ad hoc, a Windows folder, checksums."""
        suffix = "-unsigned" if unsigned else ""
        out = self.path("repo", "artifacts", "release", "1.2.3" + suffix)
        os.makedirs(out)
        app = self.path("mac", "Mindweave.app")
        program = self.write("mac/Mindweave.app/Contents/MacOS/Mindweave", "")
        subprocess.run(["clang", "-arch", "arm64", "-x", "c", "-o", program, "-"], input=b"int main(void) { return 0; }\n", check=True)
        self.write("mac/Mindweave.app/Contents/MacOS/Mindweave.dll", STAMP + library)
        self.write("mac/Mindweave.app/Contents/MacOS/Mindweave.runtimeconfig.json", RUNTIME_CONFIG)
        for name in ("libhostfxr.dylib", "libhostpolicy.dylib", "libcoreclr.dylib"):
            self.write(f"mac/Mindweave.app/Contents/MacOS/{name}", "runtime")
        self.write("mac/Mindweave.app/Contents/Resources/Mindweave.icns", "icon")
        with open(os.path.join(app, "Contents", "Info.plist"), "wb") as f:
            plistlib.dump({"CFBundleIdentifier": bundle_id, "CFBundleName": "Mindweave", "CFBundleDisplayName": "Mindweave",
                           "CFBundleExecutable": "Mindweave", "CFBundleShortVersionString": "1.2.3", "CFBundleVersion": "1.2.3",
                           "LSMinimumSystemVersion": "15.0", "CFBundleIconFile": "Mindweave", "MindweaveCommit": commit,
                           "CFBundlePackageType": "APPL"}, f)
        subprocess.run(["codesign", "--force", "--deep", "--sign", "-", app], check=True, capture_output=True)
        mac = f"Mindweave-1.2.3-macos-arm64{suffix}.zip"
        win = f"Mindweave-1.2.3-windows-x64{suffix}.zip"
        subprocess.run(["ditto", "-c", "-k", "--keepParent", app, os.path.join(out, mac)], check=True)
        self.write("win/Mindweave/Mindweave.exe", windows_program())
        self.write("win/Mindweave/Mindweave.dll", STAMP)
        self.write("win/Mindweave/Mindweave.runtimeconfig.json", windows_config)
        for name in ("hostfxr.dll", "hostpolicy.dll", "coreclr.dll"):
            self.write(f"win/Mindweave/{name}", "runtime")
        if windows_extra:
            self.write(f"win/Mindweave/{windows_extra}", "x")
        subprocess.run(["zip", "-q", "-r", "-X", os.path.join(out, win), "Mindweave"], cwd=self.path("win"), check=True)
        sums = subprocess.run(["shasum", "-a", "256", mac, win], cwd=out, check=True, capture_output=True, text=True).stdout
        with open(os.path.join(out, "SHA256SUMS.txt"), "w", encoding="utf-8") as f:
            f.write(sums)
        return out

    def check(self, *arguments):
        return self.release("check", "1.2.3", *arguments)

    def test_the_check_passes_a_whole_trial_release(self):
        self.made_up()
        done = self.check("--unsigned")
        self.assertEqual(0, done.returncode, done.stdout + done.stderr)
        self.assertIn("Info.plist: " + RELEASE_ID, done.stdout)
        self.assertIn("NOT FOR RELEASE", done.stdout)
        self.assertIn("check passed", done.stdout)

    def test_the_check_fails_an_ad_hoc_bundle_as_a_release(self):
        self.git("tag", "v1.2.3")
        self.made_up(unsigned=False, commit=self.git("rev-parse", "HEAD"))
        done = self.check()
        self.assertEqual(1, done.returncode, done.stdout + done.stderr)
        self.assertIn("(tagged v1.2.3)", done.stdout)
        self.assertIn('not "Mindweave Release Signing"', done.stderr)

    def test_the_check_fails_a_release_from_another_commit_than_the_tag(self):
        self.git("tag", "v1.2.3")
        self.made_up(unsigned=False, commit="a" * 40)
        done = self.check()
        self.assertEqual(1, done.returncode, done.stdout + done.stderr)
        self.assertIn("not " + self.git("rev-parse", "--short=7", "HEAD") + ", the commit tagged v1.2.3", done.stderr)

    def test_the_check_fails_a_development_name_in_the_ui_text(self):
        self.made_up(library="the copies the daily build’s script keeps".encode("utf-16-le"))
        done = self.check("--unsigned")
        self.assertEqual(1, done.returncode, done.stdout + done.stderr)
        self.assertIn("development names in the strings of Mindweave.dll", done.stderr)

    def test_the_check_fails_a_windows_build_without_its_runtime(self):
        self.made_up(windows_config=FRAMEWORK_CONFIG)
        done = self.check("--unsigned")
        self.assertEqual(1, done.returncode, done.stdout + done.stderr)
        self.assertIn("the Windows build does not carry its .NET runtime", done.stderr)

    def test_the_check_fails_a_wrong_checksum(self):
        out = self.made_up()
        with open(os.path.join(out, "Mindweave-1.2.3-windows-x64-unsigned.zip"), "ab") as f:
            f.write(b"\0")
        done = self.check("--unsigned")
        self.assertEqual(1, done.returncode, done.stdout + done.stderr)
        self.assertIn("a checksum does not match", done.stderr)

    def test_the_check_fails_a_development_name(self):
        self.made_up(windows_extra="daily-notes.txt")
        done = self.check("--unsigned")
        self.assertEqual(1, done.returncode, done.stdout + done.stderr)
        self.assertIn("development or channel names in file names", done.stderr)

    def test_the_check_fails_another_bundle_id(self):
        self.made_up(bundle_id="local.mindweave.daily")
        done = self.check("--unsigned")
        self.assertEqual(1, done.returncode, done.stdout + done.stderr)
        self.assertIn("CFBundleIdentifier is 'local.mindweave.daily'", done.stderr)


if __name__ == "__main__":
    unittest.main(verbosity=2)
