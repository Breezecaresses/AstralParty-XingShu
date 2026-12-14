using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.MatchPort;

namespace XingShuRuntime.Utilities
{
    /// <summary>
    /// Standalone modular entry for Skill Choice Showcase (<c>skill-choice-showcase</c>):
    /// renders native teammate card-choice overlays for Emma's 3-choice skill (<c>SelectCard</c>),
    /// Fanny's 2-choice event skill (<c>SelectEvent</c>), and reward card picks (<c>SelectRewardCard</c>).
    /// Decoupled cleanly from <c>megath-damage</c> (damage/chip math HUD).
    /// </summary>
    public sealed class SkillChoiceShowcaseModule : MonoBehaviour
    {
        internal static SkillChoiceShowcaseModule Instance { get; private set; }

        public static void Install(GameObject host)
        {
            if (!LauncherModules.CanLoad(nameof(SkillChoiceShowcaseModule))) return;
            if (host == null) return;
            if (host.GetComponent<SkillChoiceShowcaseModule>() == null)
            {
                host.AddComponent<SkillChoiceShowcaseModule>();
            }
            MatchProtocolObserver.EnsureInstalled(host);
            SelectionShowcaseOverlay.Install(host);
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}
