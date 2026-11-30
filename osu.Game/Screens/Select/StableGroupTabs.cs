// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Game.Graphics.Containers;
using osu.Game.Screens.Select.Filter;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Select
{
    /// <summary>
    /// oily (ilo, 2026-11-30): osu!stable's row of group tabs on the top bar's blue line ("Collections", "Recently Played", "By Artist",
    /// "By Difficulty", "No Grouping"), drawn with the skin's selection-tab picture. Measured from stable's default skin at 2560x1440,
    /// in stable's 768 high space from the screen's right edge.
    /// </summary>
    public partial class StableGroupTabs : CompositeDrawable
    {
        /// <summary>
        /// Where the first tab's picture starts, from the screen's right edge.
        /// </summary>
        private const float first_left = -629.3f;

        /// <summary>
        /// From one tab to the next.
        /// </summary>
        private const float step = 118.4f;

        /// <summary>
        /// How wide the tabs are drawn, against the picture's width. The selected tab is drawn at full width, over its neighbours.
        /// </summary>
        private const float inactive_width = 0.86f;

        /// <summary>
        /// The bottom of the tab pictures, on the blue line.
        /// </summary>
        private const float bottom = 77.9f;

        private static readonly (string text, GroupMode mode)[] tabs =
        {
            ("Collections", GroupMode.Collections),
            ("Recently Played", GroupMode.LastPlayed),
            ("By Artist", GroupMode.Artist),
            ("By Difficulty", GroupMode.Difficulty),
            ("No Grouping", GroupMode.None),
        };

        /// <summary>
        /// The group mode in use.
        /// </summary>
        public readonly Bindable<GroupMode> Current = new Bindable<GroupMode>();

        /// <summary>
        /// Called with the tab's group mode when one is clicked.
        /// </summary>
        public Action<GroupMode>? Selected;

        [Resolved]
        private ISkinSource skin { get; set; } = null!;

        [Resolved(CanBeNull = true)]
        private StableDefaultSkinTextures? stableDefaults { get; set; }

        private readonly Tab[] tabDrawables = new Tab[tabs.Length];

        public StableGroupTabs()
        {
            RelativeSizeAxes = Axes.Both;

            for (int i = 0; i < tabs.Length; i++)
            {
                var (text, mode) = tabs[i];

                // Later tabs are drawn over earlier ones, like stable.
                AddInternal(tabDrawables[i] = new Tab(text)
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.BottomLeft,
                    Position = new Vector2(first_left + i * step, bottom),
                    Action = () => Selected?.Invoke(mode),
                });
            }
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            skin.SourceChanged += onSkinChanged;
            onSkinChanged();

            Current.BindValueChanged(_ => updateSelected(), true);
        }

        private void onSkinChanged()
        {
            var texture = StableSkinTextures.Get(skin, stableDefaults, "selection-tab");

            foreach (var tab in tabDrawables)
                tab.SetTexture(texture);
        }

        private void updateSelected()
        {
            for (int i = 0; i < tabs.Length; i++)
            {
                bool active = tabs[i].mode == Current.Value;
                tabDrawables[i].Active = active;

                // Later tabs over earlier ones, and the selected one over all of them.
                ChangeInternalChildDepth(tabDrawables[i], active ? -100 : -i);
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            if (skin.IsNotNull())
                skin.SourceChanged -= onSkinChanged;

            base.Dispose(isDisposing);
        }

        private partial class Tab : OsuClickableContainer
        {
            private static readonly Color4 inactive_colour = new Color4(220, 21, 61, 255);

            private readonly Container background;
            private readonly StableBaselineText text;

            private bool active;
            private float fullWidth = 143;

            public bool Active
            {
                set
                {
                    active = value;
                    background.Colour = active ? Color4.White : inactive_colour;
                    text.Colour = active ? Color4.Black : Color4.White;
                    updateWidth();
                }
            }

            private void updateWidth()
            {
                Width = active ? fullWidth : fullWidth * inactive_width;

                // Stable's text sits a little right of the middle on the narrower tabs.
                text.X = active ? -3 : 7;
            }

            public Tab(string label)
            {
                // selection-tab's size; its picture has see-through edges.
                Size = new Vector2(143, 24);

                Children = new Drawable[]
                {
                    background = new Container { RelativeSizeAxes = Axes.Both },
                    text = new StableBaselineText
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        Baseline = 16,
                        Text = label,
                        Font = StableFont.Get(StableFont.TAB_SIZE, bold: true),
                    },
                };

                Active = false;
            }

            public void SetTexture(Framework.Graphics.Textures.Texture? texture)
            {
                if (texture != null)
                {
                    fullWidth = texture.DisplayWidth;
                    Height = texture.DisplayHeight;
                    background.Child = new Sprite
                    {
                        RelativeSizeAxes = Axes.Both,
                        Texture = texture,
                    };
                }
                else
                {
                    // Without a picture: the visible part of stable's default tab.
                    fullWidth = 143;
                    Height = 24;
                    background.Child = new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Horizontal = 13, Top = 2.7f },
                        Child = new Container
                        {
                            RelativeSizeAxes = Axes.Both,
                            Masking = true,
                            CornerRadius = 3,
                            Child = new Box { RelativeSizeAxes = Axes.Both },
                        },
                    };
                }

                updateWidth();
            }
        }
    }
}
