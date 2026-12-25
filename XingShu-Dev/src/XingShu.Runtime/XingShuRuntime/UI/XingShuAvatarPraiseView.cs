using UnityEngine;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// The page for Auto Praise under its old name. No tab opens it at the moment.
    /// </summary>
    internal sealed class XingShuAvatarPraiseView
    {
        private readonly XingShuAutoPraiseView _page;

        internal GameObject Root => _page.Root;

        internal XingShuAvatarPraiseView(Transform parent)
        {
            _page = new XingShuAutoPraiseView(parent);
        }

        internal void UpdateSync()
        {
            _page.UpdateSync();
        }
    }
}
