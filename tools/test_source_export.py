"""Regression checks for document migration without deleting checkout edits."""
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch
import export_source_repo as export
from project_paths import project_document


class DocumentationExportTests(unittest.TestCase):
    def test_missing_license_is_reported_on_first_export(self):
        with tempfile.TemporaryDirectory() as temp:
            root, checkout = Path(temp) / 'working', Path(temp) / 'checkout'
            root.mkdir()
            with patch.object(export, 'ROOT', root), patch.object(sys, 'argv', ['export', str(checkout)]):
                with self.assertRaisesRegex(SystemExit, 'Missing source file: LICENSE'):
                    export.main()
                self.assertFalse(any(checkout.iterdir()))

    def test_fresh_export_contains_sdk_and_distribution_files_and_keeps_license(self):
        required = [
            'LICENSE', 'tools/xingshu_sdk.py', 'tools/test_community_sdk.py',
            'tools/audit_mod_transfer.py', 'tools/test_mod_transfer.py', 'tools/test_resource_targets.py',
            'tools/export_game_catalog.py', 'tools/catalog_schema.json', 'tools/pc_resource_audit.py',
            'AstralParty-Hub/src-tauri/src/mod_resources/compat_data.json',
            'docs/guides/RESOURCE_COMPATIBILITY.md',
            'tools/community_sdk/workspace.py', 'tools/community_sdk/PluginBase.cs.in',
            'tools/community_sdk/release.py', 'tools/community_sdk/examples/events.cs',
            'tools/community_sdk/examples/replay.json', 'tools/community_sdk/studio.py',
            'tools/community_sdk/devtools.py', 'tools/community_sdk/deploy.py',
            'tools/community_sdk/console.py', 'tools/community_sdk/replay.py',
            'tools/test_sdk_deploy.py', 'tools/test_sdk_console.py', 'tools/test_sdk_replay.py',
            'tools/test_sdk_devtools.py',
            'tools/test_sdk_environment.py', 'tools/test_sdk_visual_code.py', 'tools/test_sdk_visual_editor.py',
            'tools/test_sdk_visual_project.py', 'tools/community_sdk/environment.py', 'tools/community_sdk/designer.py',
            'tools/community_sdk/visual_editor.py', 'tools/community_sdk/visual_project.py',
            'tools/community_sdk/visual_store.py',
            'tools/community_sdk/visual_code.py',
            'XingShu-Dev/src/XingShu.Runtime/XingShuRuntime/Engine/PluginInstallTransaction.cs',
            'docs/community-sdk.md',
            'XingShu-Dev/src/XingShu.Runtime/XingShuRuntime/Engine/IXingShuPlugin.cs',
            'AstralParty-Hub/scripts/communitySdkArchive.mjs',
            'AstralParty-Hub/scripts/communitySdkArchive.d.mts',
            'AstralParty-Hub/scripts/build-web.mjs', 'AstralParty-Hub/src-tauri/nsis/hooks.nsh',
            'AstralParty-Hub/src-tauri/src/bin/xingshu-core.rs',
            'XingShu-Dev/tools/generate_launcher_modules.py',
            'AstralParty-Hub/tsconfig.test.json',
            'docs/records/RELEASE_0.3.3.md',
        ]
        with tempfile.TemporaryDirectory() as temp:
            root, checkout = Path(temp) / 'working', Path(temp) / 'checkout'
            # Use tiny text fixtures and the real allowlist, without building any distribution.
            for name in set(export.FILES).union(required):
                source = root / name
                source.parent.mkdir(parents=True, exist_ok=True)
                source.write_text('fixture', encoding='utf8')
            with patch.object(export, 'ROOT', root), patch.object(sys, 'argv', ['export', str(checkout)]):
                export.main()
                for name in required:
                    self.assertEqual((checkout / name).read_text('utf8'), 'fixture')
                self.assertIn('(community-sdk.md)', (checkout / 'docs/README.md').read_text('utf8'))
                (checkout / 'LICENSE').write_text('checkout license', encoding='utf8')
                export.main()
                self.assertEqual((checkout / 'LICENSE').read_text('utf8'), 'checkout license')

    def test_packaging_reads_archived_guides(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            legacy = root / 'note.md'; legacy.write_text('local', encoding='utf8')
            self.assertEqual(project_document(root, 'note.md'), legacy)
            archived = root / 'docs/guides/note.md'
            archived.parent.mkdir(parents=True)
            archived.write_text('public', encoding='utf8')
            self.assertEqual(project_document(root, 'note.md'), archived)
            legacy.unlink()
            self.assertEqual(project_document(root, 'note.md'), archived)

    def test_links_follow_moved_documents_and_keep_fragments(self):
        source = '[guide](ANDROID_PHONE_INSTALL.md#phone) [code](tools/build.py)'
        result = export.rewrite_doc_links(source, 'GAME_UI_R7.md', 'docs/records/GAME_UI_R7.md')
        self.assertEqual(result, '[guide](../guides/ANDROID_PHONE_INSTALL.md#phone) [code](../../tools/build.py)')

    def test_external_links_and_same_document_anchors_remain(self):
        source = '[web](https://example.com/file.md) [section](#one)'
        self.assertEqual(export.rewrite_doc_links(source, 'old.md', 'docs/old.md'), source)

    def test_readme_link_rewrite_is_idempotent(self):
        source = '[records](GAME_UI_R7.md)'
        result = export.rewrite_doc_links(source, 'README.md', 'README.md')
        self.assertEqual(result, '[records](docs/records/GAME_UI_R7.md)')
        self.assertEqual(export.rewrite_doc_links(result, 'README.md', 'README.md'), result)

    def test_unknown_checkout_edits_are_preserved(self):
        with tempfile.TemporaryDirectory() as temp:
            root, checkout = Path(temp) / 'working', Path(temp) / 'checkout'
            root.mkdir(); checkout.mkdir(); (checkout / 'docs').mkdir()
            (root / 'note.md').write_text('original', encoding='utf8')
            old = checkout / 'note.md'; old.write_text('user edit', encoding='utf8')
            with patch.object(export, 'ROOT', root), patch.object(export, 'DOC_PATHS', {'note.md': 'docs/records/note.md'}):
                with self.assertRaises(SystemExit): export.migrate_root_documents(checkout)
            self.assertEqual(old.read_text('utf8'), 'user edit')


if __name__ == '__main__':
    unittest.main()
