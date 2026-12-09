"""Shared, verified Android payload history for the phone and desktop helpers."""
import hashlib
import json
from pathlib import Path
from project_paths import publish_directory

ROOT = Path(__file__).resolve().parents[1]
BASELINES = {
    '01ee8b4332fdb024fd4c5b9bfdb38ce25f9d42e0b07941765bc7cd06efdaaaa4': {
        'resourceVersion': '026',
        'bundleRelativePath': 'com.unity.addressables/AssetBundles/4da1f23c112208b0f8df2a1327b4e4ce/3c7700aa58877b365d45231b1225fcbb/__data',
    },
    '2ea82144e02b301a07a236a42706611df82a83b85a92c1b1fdd0d7a1e93a91e2': {
        'resourceVersion': '150',
        'bundleRelativePath': 'com.unity.addressables/AssetBundles/4da1f23c112208b0f8df2a1327b4e4ce/7a5e751e708c075b7272acfd3dbe1249/__data',
    },
    '77da946bf7d331351a93ff16707aab426f534b7577a771f21267478b7bc70c87': {
        'resourceVersion': '152',
        'bundleRelativePath': 'com.unity.addressables/AssetBundles/4da1f23c112208b0f8df2a1327b4e4ce/0c6650c5e9eccffde61b8397d4694f72/__data',
    },
    '10da88362ca670dacdafd9f994b62711f1503bff9c6c26a0aa958e165ab5dc5a': {
        'resourceVersion': '160',
        'bundleRelativePath': 'com.unity.addressables/AssetBundles/4da1f23c112208b0f8df2a1327b4e4ce/f34d1f473cc7580b5d29def0211599a4/__data',
    },
    '50b19244b64c1087465eb7af9533fe7a12788787cc800add91216ca9a3664641': {
        'resourceVersion': '231',
        'bundleRelativePath': 'com.unity.addressables/AssetBundles/4da1f23c112208b0f8df2a1327b4e4ce/3e4b92753122c634a4756054b762cfda/__data',
    },
    '48c15c9366db9a13f9bd91a239a70dda9e4c40491475dcc4c646d83c4344b578': {
        'resourceVersion': '232',
        'bundleRelativePath': 'com.unity.addressables/AssetBundles/4da1f23c112208b0f8df2a1327b4e4ce/17e1b6d405394b39e7d2b37c32e33ba5/__data',
    },
}


def verified_baseline(original_sha):
    baseline = BASELINES.get(original_sha)
    if baseline is None:
        raise ValueError('Unknown Android baseline; verify version and compatibility before patching')
    return baseline


def validate_baseline_manifest(manifest):
    baseline = verified_baseline(manifest['originalSha256'])
    if (manifest['bundleRelativePath'] != baseline['bundleRelativePath']
            or manifest.get('resourceVersion', baseline['resourceVersion']) != baseline['resourceVersion']):
        raise ValueError('Android resource path/version does not match its verified baseline')
    return baseline


def sha(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


KNOWN_ANDROID_VERSIONS_R160 = {
    '65a63638fa0af5fc70106ab362b63ed6ba9af0411fb40cd4c919dfc1b2915ea4': '1.0.0-android-preview8.59',
    '1b5de1af6db16aac691d36d42c782aec0dbbf44e86292d42b91ae41a1bc435fa': '1.0.0-android-preview8.60',
    'be402c19138c63fd4743197ab1dbe70c7e82315b4ad75fb4732840f60e326023': '1.0.0-android-preview8.61',
    '599a6232270ae4a12753da4ce34d4433998c6a47d0fc7dcf69020bfc618b5c66': '1.0.0-android-preview8.62',
    '4faab4631948778c730aea73924bd89eecea7a4d3e0b1244a342b95fbedaa624': '1.0.0-android-preview8.63',
    '703e96f938b188a69e5139410eeb9a64bb46ff3a31c78f68e0e1142e8a0cc168': '1.0.0-android-preview8.64',
    '27fdd2b9cf980ca66aac46c39f987b147acc442626f135cb91d15a366fb1b000': '1.0.0-android-preview8.65',
    '571cef01c2caaf558a3891814424cc73ce2bf1d21f7e2cbcf72745534a7db943': '1.0.0-android-preview8.66',
    'c5803da5c3be39979df0b660e167b5878e57248c4ecf5457a7b35221b62cd5bf': '1.0.0-android-preview8.67',
    'a67d3c76853cb858c2476cb338a99e64fc0061e2677cc18e7902a5ac92cc1cf8': '1.0.0-android-preview8.68',
    '32660194be50d3192b28fd137df47daef2ba8c5b56e3fc1ccfafc08f7f57c2d0': '1.0.0-android-preview8.69',
    'f8525ab56f1c21106caf8d9a24f69a0e9d53a77d747fe2b5f273fc2a4d7ff195': '1.0.0-android-preview8.70',
    'e3ce59d69d4e8e35cfd303d36c7f9b3bc1ebd2e1073aa95b73721ff2627c26e1': '1.0.0-android-preview8.71',
    '7911393ad4da6cba9ff84985c09f1d816f929a2546b443c2a48b76d281b1d5ee': '1.0.0-android-preview8.72',
    '625f31528494317814fa2b002ad6f080708a607fa56673a6ecb15f3814968939': '1.0.0-android-preview8.73',
}


def previous_version_map(manifest, additional_manifests=()):
    """Return {sha256_lower: runtimeVersion} for known historical Android payloads."""
    validate_baseline_manifest(manifest)
    versions = {}
    if manifest['originalSha256'] == '10da88362ca670dacdafd9f994b62711f1503bff9c6c26a0aa958e165ab5dc5a':
        versions.update(KNOWN_ANDROID_VERSIONS_R160)
    releases = publish_directory(ROOT)
    manifests = set(releases.glob('XingShu_Android_*/candidate.json'))
    manifests.update(releases.glob('XingShu_*/Android/candidate.json'))
    explicit = {Path(path).resolve() for path in additional_manifests}
    manifests.update(explicit)
    for path in sorted(manifests):
        try:
            old = json.loads(path.read_text(encoding='utf-8-sig'))
        except Exception:
            continue
        if any(old.get(key) != manifest.get(key) for key in ('platform', 'package', 'appVersion', 'originalSha256', 'bundleRelativePath')):
            continue
        ver = str(old.get('runtimeVersion') or '').strip()
        cand_sha = str(old.get('candidateSha256') or '').strip().lower()
        if ver and cand_sha:
            versions[cand_sha] = ver
    current_sha = str(manifest.get('candidateSha256') or '').strip().lower()
    vanilla_sha = str(manifest.get('originalSha256') or '').strip().lower()
    versions.pop(current_sha, None)
    versions.pop(vanilla_sha, None)
    return dict(sorted(versions.items()))


def previous_hashes(manifest, additional_manifests=()):
    # Only intact candidates for this exact game/resource build are accepted.
    validate_baseline_manifest(manifest)
    found = set()
    if manifest['originalSha256'] == '01ee8b4332fdb024fd4c5b9bfdb38ce25f9d42e0b07941765bc7cd06efdaaaa4':
        found.add('3d94697f4dc6d64c2cb5fcca56339090f54e920cd7dab6de7bcc1912347e5a0f')
    if manifest['originalSha256'] == '10da88362ca670dacdafd9f994b62711f1503bff9c6c26a0aa958e165ab5dc5a':
        found.add('fac55f465672d693fe34315601e25e3dbc1f621bc0b97903c1790e63eb3398b0')
        found.add('a4c53f8afd9e8d3cd2ffb49b7b714d466af0f5b8fe677ffdb647fbdd6d3158a7')
        found.add('c37ffa714290df9ffecd8bcaa1fee1644eede5535a952b317f4321fbe14a5ede')
        found.add('6636dc60b85ebda6096bdc1a52922e455598574a20ca69f537c459d306e657d5')
        found.add('80ffa6b0cfb025ddbfa8d16b76770e3998140d266ba9b0650089746c64bf7d92')
        found.add('bae736483576fcb7d27039cf80c494faf2b919523e7a208ae32f8f35de6f4744')
        found.add('c495d9bfaf053d3f730a5f352217624db53f4d790d86c2b76ad3820f67826952')
        found.add('ea3eb8324b3eba43b383346a7ef7f565d579a4f29c3701b197cc2129c6418f9a')
        found.add('49082db287af3659707b3b75022d9e5a865793c26dfd35e20d92e451aa32fc24')
        found.add('9da1b62b7a05e00efca9f0df6640a61fa9cd09045da147f50dd56b17a09d6d32')
        found.add('e3794b50ec7c95b5c42b07ff35ad0d10d7c16e9ba047e56d9618e11097a52c7c')
        found.add('e597a28529990a646016baaaf45aa963143885996cc38817c38b7c529cbf0b7e')
        found.add('f677f589146137b57c0baee8bc2ad30600cfafd814ceb7bc43491783db6d82a2')
        found.add('1be43212a0b1e1b44c1b937e1112862634840bf013bbb4368aa6340c61b025a5')
        found.add('58910d0118136648eeb5c7c6af185f2d25cfc9460e09e20e283846aa99d078d0')
        found.add('b0b37b7d9d4b4c8346bfe527b1ccb20b97caeaa141685f4fb76a9a4cf15bec5a')
        found.add('e82bd4e69ca0409edaa0fb35ac330864a82d729377fac593797e710efea2d278')
        found.add('32c6c4f535be59eb839585007cc666feb80cdad292cda3d7b9feae3a9890bd9d')
        found.add('32a5a2809e2a290b811ddd7e8c5edf2cd666efb2e7b8d6534c76d550953b8473')
        found.add('c04efa402477666df079eb4fbd0248f673678b6af992fc65351746d711bdaa2d')
        found.add('dfce27a771d72189aa7e4dae01696a65ece45af7b0b7139686462a5c915edf19')
        found.add('b3f9c38bd267d13119f23c18923690bdb1396707cd681f8b167bf3dbbcaa7e52')
        found.add('d1cd08bead8d68b0747af241917660c826e4c9579fc69c18430499ad173f7a96')
        found.add('3e0b55fbed60b94ca811fb93d1609bfd78c270071890efa5f9de11e4f5dc631e')
        found.add('e4b585139c467f313447eb9320080a84f41992622baf17a7eab9a0d7920e1087')
        found.add('1b5de1af6db16aac691d36d42c782aec0dbbf44e86292d42b91ae41a1bc435fa')
        found.add('be402c19138c63fd4743197ab1dbe70c7e82315b4ad75fb4732840f60e326023')
        found.add('599a6232270ae4a12753da4ce34d4433998c6a47d0fc7dcf69020bfc618b5c66')
        found.add('65a63638fa0af5fc70106ab362b63ed6ba9af0411fb40cd4c919dfc1b2915ea4')
        found.add('4faab4631948778c730aea73924bd89eecea7a4d3e0b1244a342b95fbedaa624')
        found.add('703e96f938b188a69e5139410eeb9a64bb46ff3a31c78f68e0e1142e8a0cc168')
        found.add('27fdd2b9cf980ca66aac46c39f987b147acc442626f135cb91d15a366fb1b000')
        found.update(KNOWN_ANDROID_VERSIONS_R160.keys())
    releases = publish_directory(ROOT)
    manifests = set(releases.glob('XingShu_Android_*/candidate.json'))
    manifests.update(releases.glob('XingShu_*/Android/candidate.json'))
    # Local hotfixes need the same verified upgrade path before they are packaged.
    explicit = {Path(path).resolve() for path in additional_manifests}
    manifests.update(explicit)
    for path in sorted(manifests):
        old = json.loads(path.read_text(encoding='utf-8-sig'))
        if any(old.get(key) != manifest.get(key) for key in ('platform', 'package', 'appVersion', 'originalSha256', 'bundleRelativePath')):
            if path in explicit:
                raise ValueError('Explicit previous Android manifest belongs to a different game baseline')
            continue
        payload = (path.parent / old['candidate']).resolve()
        if path.parent.resolve() not in payload.parents:
            raise ValueError('Previous Android payload escapes its package')
        if payload.is_file() and sha(payload) == old['candidateSha256']:
            found.add(old['candidateSha256'])
        elif path in explicit:
            raise ValueError('Explicit previous Android payload is missing or corrupt')
    return sorted(found - {manifest['candidateSha256'], manifest['originalSha256']})
