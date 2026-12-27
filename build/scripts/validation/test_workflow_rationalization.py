"""Security contracts for the authoritative release graph and administration handover."""
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[3]
WORKFLOWS = ROOT / '.github/workflows'


def read(name):
    return (WORKFLOWS / name).read_text(encoding='utf-8')


def jobs(text):
    body = text.split('jobs:\n', 1)[1]
    return {match[1]: match[2] for match in re.finditer(r'(?ms)^  ([\w-]+):\n(.*?)(?=^  [\w-]+:\n|\Z)', body)}


class WorkflowRationalizationTests(unittest.TestCase):
    def test_administration_contract_preserves_checks_and_protects_both_tag_namespaces(self):
        contract = json.loads((ROOT / 'docs/release/administration-contract.json').read_text())
        self.assertIn('Credential retirement and production activation require separate owner authorization.',
                      contract['status'])
        rules = contract['tagRuleset']['body']
        self.assertEqual('active', rules['enforcement'])
        self.assertEqual({'refs/tags/v*', 'refs/tags/android-v*'}, set(rules['conditions']['ref_name']['include']))
        self.assertEqual({'update', 'deletion'}, {rule['type'] for rule in rules['rules']})
        self.assertEqual([], rules['bypass_actors'])
        checks = contract['branchProtection']['body']
        self.assertTrue(checks['strict'])
        self.assertEqual({'build-test', 'Workflow Lint (actionlint)', 'Dependency Review (PR)',
                          'SAST (CodeQL C#)', 'Dependency Vulnerability Scan (.NET)', 'Secret Scan (Gitleaks)'},
                         {row['context'] for row in checks['checks']})

    def test_required_environment_contracts_reject_tags_and_bypass_and_keep_automatic_disabled(self):
        contract = json.loads((ROOT / 'docs/release/administration-contract.json').read_text())
        required = {'release-production', 'release-signing', 'android-release', 'store-release',
                    'store-reconciliation', 'fdroid-repository', 'github-pages', 'public-release-metadata'}
        self.assertTrue(required <= {row['name'] for row in contract['environments']})
        for row in contract['environments']:
            self.assertEqual([dict(name='master', type='branch')], row['deploymentPolicies'])
            self.assertFalse(row['api']['body']['can_admins_bypass'])
            self.assertEqual(dict(protected_branches=False, custom_branch_policies=True),
                             row['api']['body']['deployment_branch_policy'])
        self.assertEqual('disabled', contract['legacyRetirementGate']['default'])
        self.assertNotIn('release-automatic', {row['name'] for row in contract['environments']})

    def test_ci_has_no_legacy_production_or_rc_or_signing_entry_point(self):
        ci = read('ci.yml')
        self.assertEqual({'version-consistency', 'build-test', 'platform-validation', 'flatpak-arm64'}, set(jobs(ci)))
        self.assertNotIn('tags:', ci)
        self.assertNotIn('secrets.', ci)
        self.assertNotIn('environment:', ci)
        self.assertEqual(2, ci.count('branches: [master]'))
        self.assertNotIn('release/1.x', ci)
        self.assertNotIn('release/1.x', read('security-audit.yml'))
        self.assertIn('workflow_dispatch:', ci)
        self.assertNotIn('candidate_validation_scope', ci)
        self.assertNotRegex(ci, r'(?m)^\s+\w[\w-]*: write\s*$')
        for name in ('publish-unsigned-preview', 'legacy-release-policy', 'managed-release-tag', 'signpath_rehearsal'):
            self.assertNotIn(name, ci)
        for name in ('reusable-desktop-package.yml',):
            self.assertNotIn('-rc', read(name))
        metadata = (ROOT / 'build/scripts/orchestration/Prepare-DesktopReleaseMetadata.ps1').read_text()
        self.assertNotIn('rcNumber', metadata)
        self.assertIn('Test-ReleaseSource.ps1', metadata)

    def test_release_and_pull_request_use_the_same_codeql_category(self):
        audit = read('security-audit.yml')
        self.assertIn('  workflow_call:', audit)
        self.assertIn('  pull_request:\n    branches: [master]', audit)
        self.assertIn('uses: ./.github/workflows/security-audit.yml', jobs(read('release.yml'))['security'])
        codeql = jobs(audit)['sast-codeql']
        analyze = codeql.split('      - name: Analyze\n', 1)[1].split('      - name:', 1)[0]
        self.assertIn('uses: github/codeql-action/analyze@', analyze)
        self.assertIn('category: .github/workflows/security-audit.yml:sast-codeql', analyze)

    def test_macos_runner_is_selected_only_for_opt_in_application_ci(self):
        ci = read('ci.yml')
        validation = read('reusable-validation.yml')
        self.assertRegex(ci, r'workflow_dispatch:\n    inputs:\n      include_macos:\n')
        self.assertIn("include_macos: ${{ github.event_name == 'workflow_dispatch' && inputs.include_macos }}",
                      jobs(ci)['platform-validation'])
        self.assertIn('include_macos:\n        type: boolean\n        default: false', validation)
        self.assertIn('include_macos: false', jobs(read('release.yml'))['validation'])

        checks = jobs(validation)
        for job, runners in {
            'unix-file-security': {'ubuntu-24.04'},
            'avalonia-ui-smoke': {'windows-2025', 'ubuntu-24.04'},
            'm3-package-probe': {'windows-2025', 'ubuntu-24.04'},
        }.items():
            with self.subTest(job=job):
                expression = re.search(r"fromJSON\(format\('([^']+)',(.*?)inputs\.include_macos && '([^']+)' \|\| ''\)\)",
                                       checks[job], re.DOTALL)
                self.assertIsNotNone(expression)
                layout, base, optional = expression.groups()
                base_rows = re.findall(r"'([^']+)'", base)
                routine = json.loads(layout.format(*base_rows, ''))
                manual = json.loads(layout.format(*base_rows, optional))
                self.assertEqual(len(runners), len(routine))
                self.assertEqual(runners, {row['runner'] for row in routine})
                self.assertEqual(routine, manual[:-1])
                self.assertEqual('macos-15', manual[-1]['runner'])
                if job == 'm3-package-probe':
                    self.assertEqual('osx-arm64', manual[-1]['rid'])

    def test_android_only_release_runs_mobile_headless_layout_checks(self):
        validation = jobs(read('reusable-validation.yml'))
        android = validation['android-build-test']
        self.assertRegex(android, r"if: inputs.release_scope == 'mobile'\s+run: dotnet test "
                         r'tests/OtpHarbor.Tests.Avalonia.Headless/.* --configuration Release .*'
                         r'--filter "FullyQualifiedName~NativeStartupSplashTests\|FullyQualifiedName~FirstRunBackupReview"')
        gate = validation['integration-gate']
        self.assertIn("$required = @('android-build-test')", gate)
        self.assertIn("$required += @('unix-file-security', 'avalonia-ui-smoke')", gate)

    def test_application_ci_routes_website_prs_using_the_base_revision(self):
        ci = jobs(read('ci.yml'))
        scope = ci['version-consistency']
        self.assertIn("if: github.event_name == 'pull_request'", scope)
        self.assertIn('git show HEAD^1:build/scripts/validation/website_pr_scope.py', scope)
        self.assertIn('website_only=false', scope)
        required = ci['build-test']
        self.assertIn("if: ${{ !cancelled() }}", required)
        self.assertIn("if: needs.version-consistency.result != 'success'", required)
        self.assertIn("if: needs.version-consistency.outputs.website-only == 'true'\n"
                      '        uses: ./.github/actions/validate-website', required)
        self.assertIn("if: needs.version-consistency.outputs.website-only != 'true'\n"
                      '        uses: ./.github/actions/validate-application', required)
        self.assertIn("if: needs.version-consistency.outputs.website-only != 'true'", ci['platform-validation'])
        self.assertIn('uses: ./.github/actions/validate-website', jobs(read('pages.yml'))['build'])

    def test_website_scope_uses_the_merge_diff_and_counts_both_paths_of_a_move(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)

            def git(*args):
                subprocess.run(
                    ['git', '-c', 'commit.gpgsign=false', *args], cwd=root,
                    check=True, capture_output=True,
                )

            def scope():
                return subprocess.check_output(
                    [sys.executable, ROOT / 'build/scripts/validation/website_pr_scope.py'],
                    cwd=root, text=True,
                ).strip()

            git('init', '-b', 'master')
            git('config', 'user.name', 'CI test')
            git('config', 'user.email', 'ci-test@example.invalid')
            (root / 'src/shared/OtpHarbor.Core').mkdir(parents=True)
            (root / 'src/shared/OtpHarbor.Core/Application.cs').write_text('class Application {}\n')
            git('add', '.')
            git('commit', '-m', 'Base application')
            git('switch', '-c', 'gallery')
            (root / 'site').mkdir()
            (root / 'site/index.html').write_text('<h1>OTP Harbor</h1>\n')
            git('add', '.')
            git('commit', '-m', 'Update website')
            self.assertEqual('false', scope())
            git('switch', 'master')
            git('merge', '--no-ff', 'gallery')
            self.assertEqual('true', scope())

            git('switch', '-c', 'mixed')
            git('mv', 'src/shared/OtpHarbor.Core/Application.cs', 'site/Application.cs')
            git('commit', '-m', 'Move application source')
            git('switch', 'master')
            git('merge', '--no-ff', 'mixed')
            self.assertEqual('false', scope())

    def test_candidate_orchestration_has_only_the_direct_release_entry_point(self):
        self.assertFalse((WORKFLOWS / 'build-and-test.yml').exists())
        trigger = read('release.yml').split('\npermissions:', 1)[0]
        self.assertIn('workflow_dispatch:', trigger)
        self.assertNotRegex(trigger, r'(?m)^  (push|pull_request|schedule|workflow_call):')
        for path in WORKFLOWS.glob('*.yml'):
            self.assertNotRegex(read(path.name), r'(?m)^\s*uses: .*\.github/workflows/(?:build-and-test|release)\.yml')

    def test_production_environment_jobs_reject_validation_and_nonmaster_before_starting(self):
        for filename, identifiers in [('reusable-android-package.yml', ['package-android-release']),
                                      ('reusable-promote.yml', ['promote']),
                                      ('reusable-release-metadata.yml', ['desktop', 'android'])]:
            for identifier in identifiers:
                condition = re.search(r'^    if: (.+)$', jobs(read(filename))[identifier], re.M)[1]
                self.assertIn("github.ref == 'refs/heads/master'", condition)
                self.assertIn("inputs.mode != 'validate'", condition)
        store = jobs(read('reusable-store-submission.yml'))['store']
        self.assertIn("github.ref == 'refs/heads/master'", store)
        self.assertIn("inputs.action == 'reconcile'", store)
        self.assertIn("inputs.mode != 'validate'", store)
        self.assertIn("if: github.ref == 'refs/heads/master'", jobs(read('release-recovery.yml'))['inspect'])

    def test_signpath_is_manual_master_only_and_cannot_publish(self):
        workflow = read('signing-rehearsal.yml')
        trigger = workflow.split('permissions:', 1)[0]
        self.assertIn('workflow_dispatch:', trigger)
        self.assertNotRegex(trigger, r'(?m)^  (push|pull_request|schedule|workflow_call):')
        self.assertIn("if: github.ref == 'refs/heads/master'", workflow)
        self.assertIn('environment: signing-rehearsal', workflow)
        self.assertIn('signing-policy-slug: release-signing', workflow)
        self.assertIn('artifact-configuration-slug: windows-release-v1', workflow)
        self.assertIn('Apply-SignPathSignedPayload.ps1', workflow)
        self.assertNotRegex(workflow, r'gh release|git tag|git push|SIGNPATH_PRODUCTION_ENABLED:')

    def test_shared_store_component_preserves_build_once_and_fixed_identity(self):
        action = (ROOT / '.github/actions/package-store/action.yml').read_text()
        for name in ('Get-MicrosoftStoreVersion.ps1', 'New-MicrosoftStoreMsix.ps1', 'Save-StoreReleaseArtifact.ps1', '-VerifyOnly'):
            self.assertIn(name, action)
        self.assertIn("IdentityName = 'Legends77.OTPHarbor'", action)
        self.assertIn("Publisher = 'CN=84095A7C-6458-436E-ABF2-DC02311E25F9'", action)
        release = jobs(read('reusable-desktop-package.yml'))['package-microsoft-store-msix']
        standalone = jobs(read('store-msix.yml'))['package']
        for section in (release, standalone):
            self.assertIn('uses: ./.github/actions/package-store', section)
            self.assertNotIn('New-MicrosoftStoreMsix.ps1', section)
        self.assertIn('publish_directory: store-publish', release)
        self.assertNotRegex(release, r'dotnet (publish|build|restore)')
        self.assertIn('store-validation-', standalone)
        self.assertNotIn('Resolve-ReleasePlan.ps1', read('store-msix.yml'))
        self.assertNotIn('secrets.', standalone)

    def test_windows_lock_profile_preserves_existing_locked_dependency_entries(self):
        profiles = list(ROOT.glob('src/*/OtpHarbor.*/packages.store-win-x64.lock.json'))
        self.assertEqual(9, len(profiles))
        for profile in profiles:
            current = json.loads(profile.read_text())['dependencies']
            canonical = profile.with_name('packages.lock.json')
            if canonical.exists():
                for target, packages in json.loads(canonical.read_text())['dependencies'].items():
                    for name, value in packages.items():
                        self.assertEqual(value, current.get(target, {}).get(name), 'A Windows profile changed an existing dependency.')
        packager = (ROOT / 'platforms/windows/distribution/microsoft-store/scripts/New-MicrosoftStoreMsix.ps1').read_text()
        self.assertIn('--locked-mode -p:NuGetLockFilePath=packages.store-win-x64.lock.json', packager)

    def test_metadata_writer_is_master_only_and_confirmation_is_not_an_update_fallback(self):
        metadata = jobs(read('readme-releases.yml'))
        for identifier in ('update', 'confirm-store'):
            self.assertIn("github.ref == 'refs/heads/master'", metadata[identifier])
        self.assertIn('!inputs.store_confirmation_only', metadata['update'])
        self.assertIn('inputs.store_confirmation_only || inputs.store_package_version', metadata['confirm-store'])
        confirmation = metadata['confirm-store']
        self.assertLess(confirmation.index('Get-PublicMicrosoftStoreVersion.py'), confirmation.index('Set-PublicMicrosoftStoreVersion.ps1'))
        self.assertIn('canonical four-part retail Store version', confirmation)
        self.assertIn('gh pr create', confirmation)
        dispatcher = metadata['published-release']
        self.assertNotIn('secrets.', dispatcher)
        self.assertIn('gh workflow run readme-releases.yml', dispatcher)
        self.assertIn('--ref master', dispatcher)
        delegated = jobs(read('store-msix.yml'))['mark-public-version']
        self.assertIn('uses: ./.github/workflows/readme-releases.yml', delegated)
        self.assertIn('store_confirmation_only: true', delegated)
        self.assertNotIn('Set-PublicMicrosoftStoreVersion.ps1', delegated)

    def test_validation_has_no_appcast_or_fdroid_signing_secret_forwarding(self):
        release = read('release.yml')
        desktop = jobs(release)['desktop_metadata']
        for name in ('NETSPARKLE_PUBLIC_KEY', 'NETSPARKLE_PRIVATE_KEY'):
            self.assertIn(f"github.ref == 'refs/heads/master' && inputs.prepare_bridge && inputs.mode == 'approval' && secrets.{name}", desktop)
        for name in ('NETSPARKLE_NEXT_PUBLIC_KEY', 'NETSPARKLE_NEXT_PRIVATE_KEY'):
            self.assertIn(f"github.ref == 'refs/heads/master' && inputs.mode != 'validate' && secrets.{name}", desktop)
        self.assertNotIn('secrets.NETSPARKLE_', jobs(release)['android_metadata'])
        unsigned = jobs(read('reusable-release-metadata.yml'))['desktop-validation']
        self.assertNotIn('environment:', unsigned)
        self.assertNotIn('secrets.', unsigned)
        self.assertIn("inputs.mode != 'validate' && vars.SIGNPATH_PRODUCTION_ENABLED == 'true' && secrets.SIGNPATH_API_TOKEN || ''", release)
        self.assertIn("inputs.mode == 'validate' && format('otp-validation-{0}', github.ref)", release)
        self.assertIn("|| 'otp-production-release'", release)
        self.assertIn('group: otp-production-release', read('release-recovery.yml'))
        self.assertIn("if: github.ref == 'refs/heads/master'", jobs(read('pages.yml'))['fdroid-repository'])
        self.assertIn('environment: fdroid-repository', read('fdroid-repository.yml'))
        self.assertIn('retention-days: 14', read('fdroid-repository.yml'))

    def test_reusable_environment_credentials_use_explicit_secret_references(self):
        slots = {
            'fdroid-repository.yml': {'FDROID_INDEX_KEYSTORE_BASE64', 'FDROID_INDEX_KEYSTORE_PASSWORD'},
            'readme-releases.yml': {'GH_PAT'},
            'reusable-android-package.yml': {'ANDROID_SIGNING_KEYSTORE_BASE64', 'ANDROID_SIGNING_KEY_ALIAS',
                                             'ANDROID_SIGNING_STORE_PASSWORD', 'ANDROID_SIGNING_KEY_PASSWORD'},
            'reusable-promote.yml': {'RELEASE_APP_PRIVATE_KEY'},
            'reusable-release-metadata.yml': {'NETSPARKLE_PUBLIC_KEY', 'NETSPARKLE_PRIVATE_KEY',
                                              'NETSPARKLE_NEXT_PUBLIC_KEY', 'NETSPARKLE_NEXT_PRIVATE_KEY'},
            'reusable-store-submission.yml': {'STORE_CLIENT_SECRET'},
        }
        covered = set()
        for path in WORKFLOWS.glob('*.yml'):
            for identifier, job in jobs(read(path.name)).items():
                call = re.search(r'^    uses: \./\.github/workflows/(\S+)$', job, re.M)
                if not call or call[1] not in slots:
                    continue
                with self.subTest(workflow=path.name, job=identifier):
                    self.assertNotIn('secrets: inherit', job)
                    bindings = dict(re.findall(r'^      ([A-Z0-9_]+): (.+)$', job, re.M))
                    if call[1] == 'reusable-release-metadata.yml' and identifier == 'android_metadata':
                        self.assertFalse(bindings)
                        continue
                    covered.add(call[1])
                    self.assertEqual(slots[call[1]], set(bindings))
                    for name in slots[call[1]]:
                        if call[1] == 'reusable-release-metadata.yml':
                            boundary = ("inputs.mode != 'validate'" if '_NEXT_' in name
                                        else "inputs.prepare_bridge && inputs.mode == 'approval'")
                            self.assertIn(f"{boundary} && secrets.{name}", bindings[name])
                        else:
                            self.assertEqual(f'${{{{ secrets.{name} }}}}', bindings[name])
                            self.assertIn(f'      {name}:\n        required: true', read(call[1]))
        self.assertEqual(set(slots), covered)

    def test_recovery_never_rebuilds_or_allocates_versions(self):
        recovery = read('release-recovery.yml')
        self.assertNotRegex(recovery, r'Resolve-ReleasePlan|New-MicrosoftStoreMsix|New-AndroidRelease|dotnet (publish|build)')
        self.assertIn('Test-CandidateOrigin.ps1', recovery)
        self.assertIn('Original approved candidate.json SHA-256', recovery)

    def test_latest_store_request_is_rechecked_after_protected_approval(self):
        recovery = jobs(read('release-recovery.yml'))
        self.assertIn("inputs.target == 'store-latest' && 'submit-latest'", recovery['store'])
        self.assertIn('--verify-published candidate.json', recovery['inspect'])
        store = jobs(read('reusable-store-submission.yml'))['store']
        self.assertIn("inputs.action == 'submit-latest' && inputs.mode == 'approval'", store)
        self.assertIn("inputs.action != 'reconcile' && inputs.mode == 'approval'", store)
        self.assertIn("'store-release'", store)
        self.assertLess(store.index('Test-ReleaseEnvironment.ps1'), store.index('--verify-published candidate.json'))
        self.assertLess(store.index('--verify-published candidate.json'), store.index('secrets.STORE_CLIENT_SECRET'))

    def test_bridge_retains_attested_candidate_without_publication(self):
        release = jobs(read('release.yml'))
        self.assertIn("environment: release-production", release['bridge_approval'])
        self.assertIn("needs.bridge_approval.result == 'success'", release['desktop_metadata'])
        self.assertIn("$required += 'bridge_approval'", release['candidate'])
        self.assertIn("actions/attest-build-provenance@", release['candidate'])
        for name in ('publish_desktop', 'publish_android', 'store'):
            self.assertIn('!inputs.prepare_bridge', release[name])
        recovery = jobs(read('release-recovery.yml'))
        self.assertIn("'store-status','inspect-desktop'", recovery['inspect'])
        for name in ('github', 'store', 'metadata'):
            self.assertNotIn('inspect-desktop', recovery[name])

    def test_legacy_credential_retirement_is_trusted_policy_not_an_operator_bypass(self):
        release = read('release.yml')
        dispatch = release.split('  workflow_dispatch:', 1)[1].split('\npermissions:', 1)[0]
        self.assertNotIn('legacy', dispatch.lower())
        self.assertIn('LEGACY_RELEASE_CREDENTIALS_RETIRED: ${{ vars.LEGACY_RELEASE_CREDENTIALS_RETIRED }}', release)
        resolver = (ROOT / 'build/scripts/orchestration/Resolve-ReleasePlan.ps1').read_text()
        self.assertIn("$env:LEGACY_RELEASE_CREDENTIALS_RETIRED -cne 'true'", resolver)
        self.assertLess(resolver.index('LEGACY_RELEASE_CREDENTIALS_RETIRED'), resolver.index('Test-ReleaseTagProtection.ps1'))
        for filename in ('release-recovery.yml', 'reusable-promote.yml', 'reusable-store-submission.yml'):
            self.assertIn('LEGACY_RELEASE_CREDENTIALS_RETIRED: ${{ vars.LEGACY_RELEASE_CREDENTIALS_RETIRED }}', read(filename))
        origin = (ROOT / 'build/scripts/orchestration/Test-CandidateOrigin.ps1').read_text()
        self.assertIn("-not $ReadOnly -and $env:LEGACY_RELEASE_CREDENTIALS_RETIRED -cne 'true'", origin)

    def test_public_metadata_credential_is_owned_by_its_master_environment(self):
        for filename, caller in [('release.yml', 'refresh'), ('release-recovery.yml', 'metadata'),
                                 ('release-reconciliation.yml', 'refresh_confirmed_publication'),
                                 ('store-msix.yml', 'mark-public-version')]:
            self.assertIn('GH_PAT: ${{ secrets.GH_PAT }}', jobs(read(filename))[caller])
        workflow = read('readme-releases.yml')
        for identifier in ('update', 'confirm-store'):
            section = jobs(workflow)[identifier]
            self.assertIn('environment: public-release-metadata', section)
            self.assertIn('Test-ReleaseEnvironment.ps1 -Name public-release-metadata', section)
            self.assertLess(section.index('Test-ReleaseEnvironment.ps1'), section.index('secrets.GH_PAT'))
        self.assertNotIn('token: ${{ secrets.GH_PAT', workflow)

    def test_privileged_job_preflight_uses_trusted_working_directory_before_downloads(self):
        for filename, identifier in [('reusable-promote.yml', 'promote'), ('reusable-store-submission.yml', 'store')]:
            section = jobs(read(filename))[identifier]
            self.assertLess(section.index('Test-ReleaseEnvironment.ps1'), section.index('actions/download-artifact@'))
            preflight = section.split('      - name: Recheck', 1)[1].split('\n      - ', 1)[0]
            self.assertIn('working-directory: ${{ github.workspace }}', preflight)
            self.assertIn('$env:GITHUB_WORKSPACE/build/scripts/orchestration/Test-ReleaseEnvironment.ps1', preflight)


@unittest.skipUnless(shutil.which('pwsh'), 'PowerShell policy validation requires pwsh')
class EnvironmentPolicyTests(unittest.TestCase):
    def test_production_planning_stops_before_network_without_retirement_attestation(self):
        source = subprocess.run(['git', 'rev-parse', 'HEAD'], cwd=ROOT, capture_output=True, text=True, check=True).stdout.strip()
        script = str(ROOT / 'build/scripts/orchestration/Resolve-ReleasePlan.ps1').replace("'", "''")
        command = f"function global:gh {{ throw 'Unexpected network operation' }}; & '{script}' -Scope desktop -Mode approval"
        for ref, retired, expected in [('refs/heads/master', 'false', 'LEGACY_RELEASE_CREDENTIALS_RETIRED'),
                                       ('refs/heads/untrusted', 'true', 'trusted master')]:
            result = subprocess.run(['pwsh', '-NoProfile', '-Command', command], cwd=ROOT,
                env=os.environ | {'GITHUB_SHA': source, 'GITHUB_REF': ref, 'LEGACY_RELEASE_CREDENTIALS_RETIRED': retired},
                capture_output=True, text=True)
            self.assertNotEqual(0, result.returncode)
            self.assertTrue(expected in result.stderr, 'Production preflight did not fail at its expected authorization boundary.')
            self.assertNotIn('Unexpected network operation', result.stderr)

    def check(self, *, policies=None, bypass=False, protected=False, custom=True, reviewers=True, require_approval=True):
        environment = dict(deployment_branch_policy=dict(protected_branches=protected, custom_branch_policies=custom),
                           can_admins_bypass=bypass, protection_rules=[dict(type='required_reviewers', reviewers=[dict(type='User', reviewer={'id': 1})])] if reviewers else [])
        arguments = ['pwsh', '-NoProfile', '-File', str(ROOT / 'build/scripts/orchestration/Test-ReleaseEnvironment.ps1'),
                     '-EnvironmentJson', json.dumps(environment), '-DeploymentPoliciesJson', json.dumps(dict(branch_policies=
                        policies if policies is not None else [dict(type='branch', name='master')]))]
        if require_approval:
            arguments.append('-RequireApproval')
        return subprocess.run(arguments, capture_output=True).returncode

    def test_exact_master_reviewed_no_bypass_policy_passes(self):
        self.assertEqual(0, self.check())

    def test_legacy_tags_arbitrary_branches_broad_selectors_and_bypass_are_rejected(self):
        for settings in [dict(policies=[dict(type='branch', name='master'), dict(type='tag', name='v*')]),
                         dict(policies=[dict(type='branch', name='release/*')]), dict(protected=True),
                         dict(custom=False), dict(bypass=True), dict(reviewers=False)]:
            with self.subTest(settings=settings):
                self.assertNotEqual(0, self.check(**settings))

    def test_signing_without_duplicate_reviewer_boundary_still_requires_ref_and_bypass_protection(self):
        self.assertEqual(0, self.check(reviewers=False, require_approval=False))
        self.assertNotEqual(0, self.check(reviewers=False, require_approval=False, bypass=True))


if __name__ == '__main__':
    unittest.main()
