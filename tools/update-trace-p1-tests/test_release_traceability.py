# -*- coding: utf-8 -*-
"""P1-C 发布可追溯性/单一来源回归测试（不访问网络、不运行 dotnet、不发布）。

运行：python -m unittest discover -s tools\\update-trace-p1-tests -p "test_*.py" -v
"""
import contextlib
import importlib.util
import io
import json
import os
import tempfile
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
SCRIPT = os.path.join(REPO, "tools", "release_github.py")
SPEC = importlib.util.spec_from_file_location("gtbox_release_github", SCRIPT)
rg = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(rg)


class ReleaseTraceabilityTests(unittest.TestCase):
    def setUp(self):
        self.saved = (rg.ROOT, rg.DIST, rg.MANIFEST_PATH)
        self.tmp = tempfile.TemporaryDirectory(prefix="gtbox-release-test-")
        self.addCleanup(self.tmp.cleanup)
        self.root = self.tmp.name
        os.makedirs(os.path.join(self.root, "docs"), exist_ok=True)
        os.makedirs(os.path.join(self.root, "dist"), exist_ok=True)
        rg.ROOT = self.root
        rg.DIST = os.path.join(self.root, "dist")
        rg.MANIFEST_PATH = os.path.join(self.root, "dist", "gtbox-update.json")
        self.version = "1.85.35"
        self.note_path = os.path.join(self.root, "docs", "release-notes-1.85.35.md")
        with open(self.note_path, "wb") as f:
            # BOM + CRLF + 两侧空白：都必须被规范化成同一份字节。
            f.write("\ufeff  # GTBox 1.85.35\r\n\r\n- 修复更新清单\r\n\r\n".encode("utf-8"))
        self.commit = "c" * 40
        self.setup_sha = "a" * 64
        self.zip_sha = "b" * 64

    def tearDown(self):
        rg.ROOT, rg.DIST, rg.MANIFEST_PATH = self.saved

    def test_notes_have_one_versioned_source_and_are_canonicalized(self):
        notes, path = rg.load_notes(None, self.version)
        self.assertEqual(notes, "# GTBox 1.85.35\n\n- 修复更新清单\n")
        self.assertEqual(os.path.realpath(path), os.path.realpath(self.note_path))
        # 显式传入同一文件（相对/绝对形式）都可以，内容逐字节一致。
        notes2, _ = rg.load_notes(self.note_path, self.version)
        self.assertEqual(notes, notes2)
        # 任意其他 notes 文件（即使是合法 UTF-8 非空文本）必须拒绝。
        other = os.path.join(self.root, "other-notes.md")
        with open(other, "w", encoding="utf-8") as f:
            f.write("# 另一份说明\n")
        with self.assertRaises(rg.ReleaseError):
            rg.load_notes(other, self.version)
        os.remove(self.note_path)
        with self.assertRaises(rg.ReleaseError):
            rg.load_notes(None, self.version)

    def test_manifest_is_canonical_and_powershell_emit_path_matches_bytes(self):
        notes, _ = rg.load_notes(None, self.version)
        manifest, expected = rg.build_manifest(
            self.version, notes, self.setup_sha, 100, self.zip_sha, 50, self.commit)
        self.assertEqual(manifest["sourceCommit"], self.commit)
        self.assertEqual(manifest["notes"], notes)
        self.assertEqual(json.loads(expected.decode("utf-8")), manifest)
        self.assertTrue(expected.endswith(b"\n"))
        self.assertEqual(expected, (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8"))

        # 模拟 publish_release.ps1 的调用：同一文件经 --emit-manifest-out 必须逐字节相同。
        emit_path = os.path.join(self.root, "dist", "emitted.json")
        argv = [
            self.version, self.note_path, "--emit-manifest-out", emit_path,
            "--setup-sha256", self.setup_sha, "--setup-size", "100",
            "--zip-sha256", self.zip_sha, "--zip-size", "50", "--source-commit", self.commit,
        ]
        with contextlib.redirect_stdout(io.StringIO()):
            self.assertEqual(rg.main(argv), 0)
        with open(emit_path, "rb") as f:
            self.assertEqual(f.read(), expected)
        # 输出清单能用仓库客户端同口径的字段校验：版本、size、sha256、sourceCommit 均存在。
        roundtrip = json.loads(expected.decode("utf-8"))
        self.assertEqual(roundtrip["size"], 100)
        self.assertEqual(roundtrip["portableSize"], 50)
        self.assertEqual(len(roundtrip["sha256"]), 64)
        self.assertEqual(len(roundtrip["portableSha256"]), 64)

    def test_emitter_rejects_bad_hashes_sizes_and_commits(self):
        base = [
            self.version, self.note_path, "--emit-manifest-out", os.path.join(self.root, "bad.json"),
            "--setup-sha256", self.setup_sha, "--setup-size", "1",
            "--zip-sha256", self.zip_sha, "--zip-size", "1", "--source-commit", self.commit,
        ]
        self.assertEqual(rg.main(base), 0)
        variants = [
            base[:5] + ["z" * 64] + base[6:],                        # 非法 setup sha
            base[:-5] + ["0"] + base[-4:],                            # setup size 0
            base[:-3] + ["0"] + base[-2:],                            # zip size 0
            base[:-1] + ["xyz"],                                      # 非法 commit
            base[:1] + [os.path.join(self.root, "docs", "release-notes-9.9.9.md")] + base[2:],
        ]
        for argv in variants:
            with contextlib.redirect_stdout(io.StringIO()), contextlib.redirect_stderr(io.StringIO()):
                self.assertEqual(rg.main(argv), 1, argv)

    def test_embedded_versions_and_source_commit(self):
        target_parts = rg.validate_version(self.version)
        setup_info = {"productVersion": self.version, "fileVersion": ""}
        zip_info = {"productVersion": self.version + "+" + self.commit, "fileVersion": self.version + ".0"}
        rg.validate_embedded_versions(setup_info, zip_info, target_parts, self.version)
        self.assertEqual(rg.assert_embedded_commit(zip_info["productVersion"], "zip GTBox.exe", self.commit), self.commit)
        # 旧提交（本次 1.85.33/1.85.34 的真实故障形态）、缺提交、短 SHA、非十六进制都必须拒绝。
        for raw in [
            self.version + "+" + "d" * 40,
            self.version,
            self.version + "+" + self.commit[:12],
            self.version + "+" + "z" * 40,
            self.version + "+" + self.commit + ".extra",
        ]:
            with self.assertRaises(rg.ReleaseError, msg=raw):
                rg.assert_embedded_commit(raw, "zip GTBox.exe", self.commit)
        with self.assertRaises(rg.ReleaseError):
            rg.validate_embedded_versions(
                setup_info, {"productVersion": "1.85.36+" + self.commit, "fileVersion": "1.85.36.0"},
                target_parts, self.version)

    def test_build_info_requires_clean_matching_version_and_commit(self):
        good = {
            "schemaVersion": 1, "product": "GTBox", "version": self.version,
            "sourceCommit": self.commit, "sourceTreeClean": True, "builtAtUtc": "2026-12-19T00:00:00Z",
        }
        self.assertEqual(rg.validate_build_info(good, self.version, self.commit), self.commit)
        mutations = [
            ("schemaVersion", 2), ("product", "Other"), ("version", "1.85.36"),
            ("sourceCommit", "d" * 40), ("sourceCommit", ""), ("sourceTreeClean", False),
            ("sourceTreeClean", "true"), ("builtAtUtc", ""),
        ]
        for key, value in mutations:
            bad = dict(good)
            bad[key] = value
            with self.assertRaises(rg.ReleaseError, msg=key):
                rg.validate_build_info(bad, self.version, self.commit)
        for bad in [None, [], "text"]:
            with self.assertRaises(rg.ReleaseError):
                rg.validate_build_info(bad, self.version, self.commit)

    def test_publishers_are_wired_to_single_manifest_source(self):
        with open(os.path.join(REPO, "dist", "setup_pkg", "publish_release.ps1"), "r", encoding="utf-8-sig") as f:
            ps = f.read()
        self.assertIn("tools\\release_github.py", ps)
        self.assertIn("--emit-manifest-out", ps)
        self.assertIn("docs\\release-notes-$Version.md", ps)
        self.assertIn("Assert-EmbeddedCommit", ps)
        self.assertIn("Assert-ZipBuildInfo", ps)
        # PowerShell 不得再自行组装/序列化清单（由 Python 唯一实现）。
        self.assertNotIn("$manifest = [ordered]@{", ps)
        self.assertNotIn("portableSha256 = $zipSha", ps)
        with open(os.path.join(REPO, "publish.ps1"), "r", encoding="utf-8-sig") as f:
            build = f.read()
        self.assertIn("-p:SourceRevisionId=$commit", build)
        self.assertIn("-p:IncludeSourceRevisionInInformationalVersion=true", build)
        self.assertIn("build-info.json", build)
        self.assertIn("AllowDirtyBuild", build)
        with open(os.path.join(REPO, "dist", "setup_pkg", "build_setup.ps1"), "r", encoding="utf-8-sig") as f:
            setup = f.read()
        self.assertIn("build-info.json", setup)
        self.assertIn("sourceTreeClean", setup)
        self.assertIn("sourceCommit", setup)

    def test_current_repo_notes_for_1_85_34_is_loadable(self):
        # 临时恢复真实 ROOT 验证仓库说明文件（不修改该文件）。
        saved = rg.ROOT
        try:
            rg.ROOT = REPO
            notes, path = rg.load_notes(None, "1.85.34")
        finally:
            rg.ROOT = saved
        self.assertTrue(notes.startswith("# GTBox 1.85.34"))
        self.assertTrue(path.endswith(os.path.join("docs", "release-notes-1.85.34.md")))
        self.assertTrue(notes.endswith("\n") and "\r" not in notes)


if __name__ == "__main__":
    unittest.main(verbosity=2)
