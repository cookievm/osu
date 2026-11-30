// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Framework.Threading;
using osu.Game.Beatmaps;
using osu.Game.Collections;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Input.Bindings;
using osu.Game.Localisation;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Screens.Select.Filter;
using osu.Game.Graphics.Sprites;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.Screens.Select
{
    public sealed partial class FilterControl : OverlayContainer
    {
        // taken from draw visualiser. used for carousel alignment purposes.
        public const float HEIGHT_FROM_SCREEN_TOP = 141 - corner_radius;

        private const float corner_radius = 10;

        public IBindable<BeatmapSetInfo?> ScopedBeatmapSet { get; } = new Bindable<BeatmapSetInfo?>();

        private SongSelectSearchTextBox searchTextBox = null!;
        private ShearedToggleButton showConvertedBeatmapsButton = null!;
        private DifficultyRangeSlider difficultyRangeSlider = null!;
        private ShearedDropdown<SortMode> sortDropdown = null!;
        private ShearedDropdown<GroupModeDropdownItem> groupDropdown = null!;
        private CollectionDropdown collectionDropdown = null!;

        // oily: lazer's look and osu!stable's look (see SongSelectSearchBarLayout.Style).
        private Container lazerBackground = null!;
        private Drawable starRatingRow = null!;
        private Drawable stableSearchLabel = null!;
        private OsuSpriteText stableSearchText = null!;

        private bool stableLook;

        /// <summary>
        /// oily: draws the search like osu!stable's (on the stable top bar behind song select, see StableSongSelectTop): "Search: ..." text instead of lazer's text box, and no star rating bar.
        /// Typing still goes to the (now invisible) text box.
        /// </summary>
        public bool StableLook
        {
            get => stableLook;
            set
            {
                if (stableLook == value)
                    return;

                stableLook = value;

                if (IsLoaded)
                    updateLook();
            }
        }

        private void updateLook()
        {
            lazerBackground.Alpha = stableLook ? 0 : 1;
            starRatingRow.Alpha = stableLook ? 0 : 1;
            stableSearchLabel.Alpha = stableLook ? 1 : 0;
            StableControls.Alpha = stableLook ? 1 : 0;
            lazerSortRow.Alpha = stableLook ? 0 : 1;
            searchTextBox.Colour = stableLook ? Colour4.Transparent : Colour4.White;
        }

        private void updateStableSearchText(string text)
        {
            stableSearchText.Text = string.IsNullOrEmpty(text) ? "Type to search!" : text;
            stableSearchText.Colour = Colour4.White;
        }

        // oily: the parts a skin can colour one by one.
        public Drawable SearchBox => searchTextBox;
        public Drawable StarRatingBar => difficultyRangeSlider;
        public Drawable ShowConvertsButton => showConvertedBeatmapsButton;
        public Drawable SortDropdown => sortDropdown;
        public Drawable GroupDropdown => groupDropdown;
        public Drawable CollectionDropdown => collectionDropdown;
        private readonly Bindable<string> configCollectionFilter = new Bindable<string>();

        /// <summary>
        /// An optional method which can force certain criteria adjustments.
        /// </summary>
        public Action<FilterCriteria>? ApplyRequiredCriteria { get; set; }

        [Resolved]
        private ISongSelect? songSelect { get; set; }

        [Resolved]
        private IBindable<RulesetInfo> ruleset { get; set; } = null!;

        [Resolved]
        private IBindable<IReadOnlyList<Mod>> mods { get; set; } = null!;

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        private IBindable<APIUser> localUser = null!;
        private readonly IBindableList<int> localUserFavouriteBeatmapSets = new BindableList<int>();

        public LocalisableString StatusText
        {
            get => searchTextBox.StatusText;
            set => searchTextBox.StatusText = value;
        }

        public event Action<FilterCriteria>? CriteriaChanged;

        private FilterCriteria currentCriteria = null!;

        private IDisposable? collectionsSubscription;

        [BackgroundDependencyLoader]
        private void load(IAPIProvider api)
        {
            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;

            Shear = OsuGame.SHEAR;
            Margin = new MarginPadding { Top = -corner_radius, Right = -40 };

            InternalChildren = new Drawable[]
            {
                lazerBackground = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    CornerRadius = corner_radius,
                    Masking = true,
                    Child = new WedgeBackground
                    {
                        Panel = OilyPanel.SongSearch,
                        Anchor = Anchor.TopRight,
                        Scale = new Vector2(-1, 1),
                    }
                },
                new ReverseChildIDFillFlowContainer<Drawable>
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Vertical,
                    Padding = new MarginPadding { Top = corner_radius + 5, Bottom = 2, Right = 40f, Left = 2f },
                    Children = new Drawable[]
                    {
                        new ReverseChildIDFillFlowContainer<Drawable>
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Direction = FillDirection.Vertical,
                            Spacing = new Vector2(0f, 5f),
                            Children = new Drawable[]
                            {
                                new Container
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Shear = -OsuGame.SHEAR,
                                    Children = new Drawable[]
                                    {
                                        searchTextBox = new SongSelectSearchTextBox
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            HoldFocus = true,
                                            ScopedBeatmapSet = { BindTarget = ScopedBeatmapSet },
                                        },
                                    },
                                },
                                starRatingRow = new GridContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Shear = -OsuGame.SHEAR,
                                    RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                                    ColumnDimensions = new[]
                                    {
                                        new Dimension(),
                                        new Dimension(GridSizeMode.Absolute), // can probably be removed?
                                        new Dimension(GridSizeMode.AutoSize),
                                    },
                                    Content = new[]
                                    {
                                        new[]
                                        {
                                            difficultyRangeSlider = new DifficultyRangeSlider
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                MinRange = 0.1f,
                                            },
                                            Empty(),
                                            showConvertedBeatmapsButton = new ShearedToggleButton
                                            {
                                                Anchor = Anchor.Centre,
                                                Origin = Anchor.Centre,
                                                AutoSizeAxes = Axes.X,
                                                Text = UserInterfaceStrings.ShowConverts,
                                                Height = 30f,
                                            },
                                        },
                                    }
                                },
                                lazerSortRow = new GridContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    Height = 30,
                                    Shear = -OsuGame.SHEAR,
                                    RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                                    ColumnDimensions = new[]
                                    {
                                        new Dimension(maxSize: 180),
                                        new Dimension(GridSizeMode.Absolute, 5),
                                        new Dimension(maxSize: 180),
                                        new Dimension(GridSizeMode.Absolute, 5),
                                        new Dimension(),
                                        new Dimension(GridSizeMode.AutoSize),
                                    },
                                    Content = new[]
                                    {
                                        new[]
                                        {
                                            sortDropdown = new ShearedDropdown<SortMode>(SongSelectStrings.Sort)
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                Items = Enum.GetValues<SortMode>(),
                                            },
                                            Empty(),
                                            groupDropdown = new GroupModeDropdown(SongSelectStrings.Group)
                                            {
                                                RelativeSizeAxes = Axes.X,
                                            },
                                            Empty(),
                                            collectionDropdown = new CollectionDropdown
                                            {
                                                RelativeSizeAxes = Axes.X,
                                            },
                                        }
                                    }
                                },
                            },
                        },
                        new ScopedBeatmapSetDisplay
                        {
                            ScopedBeatmapSet = { BindTarget = ScopedBeatmapSet },
                        }
                    },
                },
            };

            // oily (ilo, 2026-11-27): stable's search text and its group, sort and collection boxes, where osu!stable puts them
            // (measured from stable at 768 high, from the screen's right edge). Song select shows them in front of the cards.
            StableControls.Children = new Drawable[]
            {
                // (ilo, 2026-11-30) Stable's dark panel under the blue line, behind the search text (measured from stable's default skin).
                // (ilo, 2026-11-30) Stable's see-through dark box behind the search text, measured from stable's default skin with text typed:
                // it fades in on the left and at the bottom, is a bit darker just under the blue line, and grows down when a "matches found" line shows.
                stableSearchBackground = new Container
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                    Y = 81.6f,
                    Width = 370.1f,
                    Height = search_box_height,
                    Alpha = search_box_alpha,
                    Colour = Color4.Black,
                    Children = new Drawable[]
                    {
                        new Container
                        {
                            RelativeSizeAxes = Axes.Both,
                            Padding = new MarginPadding { Bottom = search_box_fade_bottom },
                            Children = new Drawable[]
                            {
                                new Box
                                {
                                    RelativeSizeAxes = Axes.Y,
                                    Width = search_box_fade_left,
                                    Colour = ColourInfo.GradientHorizontal(Color4.White.Opacity(0), Color4.White),
                                },
                                new Container
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Padding = new MarginPadding { Left = search_box_fade_left },
                                    Children = new Drawable[]
                                    {
                                        new Box { RelativeSizeAxes = Axes.Both },
                                        // Darker just under the blue line.
                                        new Box
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            Height = 4.3f,
                                            Colour = ColourInfo.GradientVertical(Color4.White.Opacity(0.8f), Color4.White.Opacity(0)),
                                        },
                                    },
                                },
                            },
                        },
                        // The bottom left corner fades both ways.
                        new Box
                        {
                            Anchor = Anchor.BottomLeft,
                            Origin = Anchor.BottomLeft,
                            Size = new Vector2(search_box_fade_left, search_box_fade_bottom),
                            Colour = new ColourInfo
                            {
                                TopLeft = Color4.White.Opacity(0),
                                TopRight = Color4.White,
                                BottomLeft = Color4.White.Opacity(0),
                                BottomRight = Color4.White.Opacity(0),
                            },
                        },
                        // The bottom fade starts after the left fade, so it doesn't poke out at the bottom left corner.
                        new Container
                        {
                            Anchor = Anchor.BottomLeft,
                            Origin = Anchor.BottomLeft,
                            RelativeSizeAxes = Axes.X,
                            Height = search_box_fade_bottom,
                            Padding = new MarginPadding { Left = search_box_fade_left },
                            Child = new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                                Colour = ColourInfo.GradientVertical(Color4.White, Color4.White.Opacity(0)),
                            },
                        },
                    },
                },
                stableMatchesText = new StableBaselineText
                {
                    Anchor = Anchor.TopRight,
                    X = -348.6f,
                    Baseline = 119.5f,
                    Font = StableFont.Get(StableFont.SEARCH_SIZE * 0.92f, bold: true),
                    Alpha = 0,
                },
                stableSearchLabel = new FillFlowContainer
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopLeft,
                    Position = new Vector2(-348, StableFont.SEARCH_BASELINE - StableFont.SEARCH_SIZE * 0.78f),
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(9, 0),
                    Children = new Drawable[]
                    {
                        stableSearchWord = new OsuSpriteText
                        {
                            Text = "Search:",
                            Colour = new Color4(171, 252, 47, 255),
                            Font = StableFont.Get(StableFont.SEARCH_SIZE, bold: true),
                            Shadow = false,
                        },
                        stableSearchText = new OsuSpriteText
                        {
                            Font = StableFont.Get(StableFont.SEARCH_SIZE, bold: true),
                            Shadow = false,
                        },
                    },
                },
                stableCollectionDropdown = new StableDropdown<CollectionFilterMenuItem>
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                    Position = new Vector2(-508, 85),
                    Width = 112,
                    MirrorItemsOf = collectionDropdown,
                    TextFor = c => c.CollectionName,
                    AccentColour = new Color4(255, 102, 170, 255),
                },
                stableGroupDropdown = new StableDropdown<GroupModeDropdownItem>
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                    Position = new Vector2(-285, 25.6f),
                    Width = 191,
                    MirrorItemsOf = groupDropdown,
                    TextFor = g => g.Value == GroupMode.None ? "No Grouping" : LocalisableString.Interpolate($"By {g.Text}"),
                    AccentColour = new Color4(121, 162, 191, 255),
                },
                stableSortDropdown = new StableDropdown<SortMode>
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                    Position = new Vector2(-15, 25.6f),
                    Width = 191,
                    MirrorItemsOf = sortDropdown,
                    TextFor = s => LocalisableString.Interpolate($"By {s.GetLocalisableDescription()}"),
                    AccentColour = new Color4(145, 175, 115, 255),
                },
                // Stable's "Group" and "Sort" words and its group tabs, when the skin doesn't paint its own top right.
                stableDefaultParts = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Children = new Drawable[]
                    {
                        new StableBaselineText
                        {
                            Anchor = Anchor.TopRight,
                            X = -563.2f,
                            Baseline = StableFont.GROUP_LABEL_BASELINE,
                            Text = "Group",
                            Font = StableFont.Get(StableFont.GROUP_LABEL_SIZE, light: true),
                            Colour = new Color4(141, 188, 222, 255),
                        },
                        new StableBaselineText
                        {
                            Anchor = Anchor.TopRight,
                            X = -264.5f,
                            Baseline = StableFont.GROUP_LABEL_BASELINE,
                            Text = "Sort",
                            Font = StableFont.Get(StableFont.GROUP_LABEL_SIZE, light: true),
                            Colour = new Color4(166, 200, 133, 255),
                        },
                    },
                },
                // Clickable even when hidden: skins that paint their own top right (like Snowy Circles) paint their tabs where stable's are.
                stableGroupTabs = new StableGroupTabs
                {
                    AlwaysPresent = true,
                    Selected = setGroup,
                },
                // Buttons that only exist in a skin's own top right picture (like WhiteCat's): see updateStableSkinPanel.
                stableSkinButtons = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Children = new Drawable[]
                    {
                        new StableSkinButton(-503, 85, 28, 24, () => setGroup(GroupMode.LastPlayed)),
                        new StableSkinButton(-359, 62, 93, 20, () => setGroup(GroupMode.Artist)),
                        new StableSkinButton(-266, 62, 91, 20, () => setGroup(GroupMode.Difficulty)),
                        new StableSkinButton(-98, 62, 98, 22, () => setGroup(GroupMode.None)),
                    },
                },
            };

            stableGroupDropdown.Current.BindTo(groupDropdown.Current);
            stableSortDropdown.Current.BindTo(sortDropdown.Current);
            stableCollectionDropdown.Current.BindTo(collectionDropdown.Current);
            groupDropdown.Current.BindValueChanged(g => stableGroupTabs.Current.Value = g.NewValue?.Value ?? GroupMode.None, true);

            localUser = api.LocalUser.GetBoundCopy();
            localUserFavouriteBeatmapSets.BindTo(api.LocalUserState.FavouriteBeatmapSets);
        }

        /// <summary>
        /// oily: stable's search text and group, sort and collection boxes. Song select puts this in front of the cards; it shows while <see cref="StableLook"/> is on.
        /// </summary>
        public Container StableControls { get; } = new Container
        {
            RelativeSizeAxes = Axes.Both,
            Alpha = 0,
        };

        private GridContainer lazerSortRow = null!;
        private Drawable stableSearchWord = null!;
        private Container stableSkinButtons = null!;
        private Container stableDefaultParts = null!;
        private Container stableSearchBackground = null!;
        private StableBaselineText stableMatchesText = null!;

        private const float search_box_alpha = 0.38f;
        private const float search_box_fade_left = 7.5f;
        private const float search_box_fade_bottom = 5.9f;
        private const float search_box_height = 33;
        private const float search_box_height_with_matches = 52.8f;

        private int? stableMatchCount;

        /// <summary>
        /// oily: how many beatmaps the search found, for stable's "N matches found!" line.
        /// </summary>
        public int? StableMatchCount
        {
            set
            {
                stableMatchCount = value;
                updateStableMatches();
            }
        }

        private void updateStableMatches()
        {
            if (!IsLoaded)
                return;

            bool searching = !string.IsNullOrEmpty(searchTextBox.Current.Value) && stableMatchCount != null && !stableSkinPanel.Value;

            stableMatchesText.Text = stableMatchCount == 0 ? "No matches found!" : $"{stableMatchCount} matches found!";
            stableMatchesText.Alpha = searching ? 1 : 0;
            stableSearchBackground.Height = searching ? search_box_height_with_matches : search_box_height;
        }
        private StableGroupTabs stableGroupTabs = null!;

        [Resolved(CanBeNull = true)]
        private SongSelectPieceRegistry? pieceRegistry { get; set; }

        private readonly IBindable<bool> stableSkinPanel = new BindableBool();

        private void setGroup(GroupMode mode)
        {
            var item = groupDropdown.Items.FirstOrDefault(i => i.Value == mode);

            if (item != null)
                groupDropdown.Current.Value = item;
        }

        /// <summary>
        /// oily (ilo, 2026-11-27): when the skin paints its own top right (collections, search, group buttons, like WhiteCat), its pictures are the buttons:
        /// the collection box draws nothing over them, the "Search:" word is left to the picture, and the painted group buttons work.
        /// </summary>
        private void updateStableSkinPanel(bool panel)
        {
            // Stable has no collection box: its default top bar picks collections with the "Collections" tab.
            stableCollectionDropdown.HeaderHidden = panel;
            stableCollectionDropdown.Alpha = panel ? 1 : 0;
            stableSearchWord.Alpha = panel ? 0 : 1;
            stableSearchLabel.X = panel ? -277 : -348;
            stableSkinButtons.Alpha = panel ? 1 : 0;
            stableDefaultParts.Alpha = panel ? 0 : 1;
            stableGroupTabs.Alpha = panel ? 0 : 1;
            updateStableMatches();
            stableSearchBackground.Alpha = panel ? 0 : search_box_alpha;
        }
        private StableDropdown<GroupModeDropdownItem> stableGroupDropdown = null!;
        private StableDropdown<SortMode> stableSortDropdown = null!;
        private StableDropdown<CollectionFilterMenuItem> stableCollectionDropdown = null!;

        protected override void LoadComplete()
        {
            base.LoadComplete();

            // oily: a skin's own top right picture.
            if (pieceRegistry != null)
                stableSkinPanel.BindTo(pieceRegistry.StableSkinPanel);
            stableSkinPanel.BindValueChanged(p => updateStableSkinPanel(p.NewValue), true);

            // oily: stable's search text follows what's typed.
            searchTextBox.Current.BindValueChanged(t =>
            {
                updateStableSearchText(t.NewValue);
                updateStableMatches();
            }, true);
            updateLook();

            difficultyRangeSlider.LowerBound = config.GetBindable<double>(OsuSetting.DisplayStarsMinimum);
            difficultyRangeSlider.UpperBound = config.GetBindable<double>(OsuSetting.DisplayStarsMaximum);
            config.BindWith(OsuSetting.ShowConvertedBeatmaps, showConvertedBeatmapsButton.Active);
            config.BindWith(OsuSetting.SongSelectSortingMode, sortDropdown.Current);
            config.BindWith(OsuSetting.SongSelectCollectionFilter, configCollectionFilter);

            ruleset.BindValueChanged(_ => updateCriteria());
            mods.BindValueChanged(m =>
            {
                // The following is a note carried from old song select and may not be a valid reason anymore:
                // // Mods are updated once by the mod select overlay when song select is entered,
                // // regardless of if there are any mods or any changes have taken place.
                // // Updating the criteria here so early triggers a re-ordering of panels on song select, via... some mechanism.
                // // Todo: Investigate/fix and potentially remove this.
                // TODO: this might be simply removable with the new song select & carousel code.
                if (m.NewValue.SequenceEqual(m.OldValue))
                    return;

                var rulesetCriteria = currentCriteria.RulesetCriteria;
                if (rulesetCriteria?.FilterMayChangeFromMods(currentCriteria, m) == true)
                    updateCriteria();
            });

            searchTextBox.Current.BindValueChanged(_ => updateCriteria());

            ScheduledDelegate? sliderDebounce = null;

            // For slider dragging (where input events can arrive very often), even creating criteria can have
            // overhead, especially when a collection is selected (see ToImmutableHashSet() call).
            void debouncedUpdateCriteria()
            {
                sliderDebounce?.Cancel();
                sliderDebounce = Scheduler.AddDelayed(() => updateCriteria(), 50);
            }

            difficultyRangeSlider.LowerBound.BindValueChanged(_ => debouncedUpdateCriteria());
            difficultyRangeSlider.UpperBound.BindValueChanged(_ => debouncedUpdateCriteria());

            showConvertedBeatmapsButton.Active.BindValueChanged(_ => updateCriteria());
            sortDropdown.Current.BindValueChanged(_ => updateCriteria());
            groupDropdown.Current.BindValueChanged(_ => updateCriteria());
            configCollectionFilter.BindValueChanged(_ => updateCriteria());
            collectionsSubscription = realm.RegisterForNotifications(r => r.All<BeatmapCollection>(), (_, changeSet) =>
            {
                if (changeSet != null && groupDropdown.Current.Value.Value == GroupMode.Collections)
                    updateCriteria();
            });

            localUser.BindValueChanged(_ => updateCriteria());
            localUserFavouriteBeatmapSets.BindCollectionChanged((_, _) => updateCriteria());
            ScopedBeatmapSet.BindValueChanged(_ => updateCriteria(clearScopedSet: false));

            updateCriteria();
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            collectionsSubscription?.Dispose();
        }

        /// <summary>
        /// Creates a <see cref="FilterCriteria"/> based on the current state of the controls.
        /// </summary>
        public FilterCriteria CreateCriteria()
        {
            string query = searchTextBox.Current.Value;
            bool isValidUser = localUser.Value.Id > 1;

            IEnumerable<string>? collectionBeatmapMD5Hashes = null;

            if (Guid.TryParse(configCollectionFilter.Value, out var collectionId))
                collectionBeatmapMD5Hashes = realm.Run(r => r.Find<BeatmapCollection>(collectionId)?.BeatmapMD5Hashes.ToImmutableHashSet());

            var criteria = new FilterCriteria
            {
                SelectedBeatmapSet = ScopedBeatmapSet.Value,
                Sort = sortDropdown.Current.Value,
                Group = groupDropdown.Current.Value?.Value ?? GroupMode.None,
                AllowConvertedBeatmaps = showConvertedBeatmapsButton.Active.Value,
                Ruleset = ruleset.Value,
                Mods = mods.Value,
                CollectionBeatmapMD5Hashes = collectionBeatmapMD5Hashes,
                LocalUserId = isValidUser ? localUser.Value.Id : null,
                LocalUserUsername = isValidUser ? localUser.Value.Username : null,
            };

            if (!difficultyRangeSlider.LowerBound.IsDefault)
                criteria.UserStarDifficulty.Min = difficultyRangeSlider.LowerBound.Value;

            if (!difficultyRangeSlider.UpperBound.IsDefault)
                criteria.UserStarDifficulty.Max = difficultyRangeSlider.UpperBound.Value;

            criteria.RulesetCriteria = ruleset.Value.CreateInstance().CreateRulesetFilterCriteria();

            FilterQueryParser.ApplyQueries(criteria, query);

            ApplyRequiredCriteria?.Invoke(criteria);

            return criteria;
        }

        private void updateCriteria(bool clearScopedSet = true)
        {
            if (clearScopedSet && ScopedBeatmapSet.Value != null)
            {
                songSelect?.UnscopeBeatmapSet();
                // because `ScopedBeatmapSet` has a value change callback bound to it that calls `updateCriteria()` again,
                // we can just do nothing other than clear it to avoid extra work and duplicated `CriteriaChanged` invocations
                return;
            }

            currentCriteria = CreateCriteria();
            CriteriaChanged?.Invoke(currentCriteria);
        }

        /// <summary>
        /// Set the query to the search text box.
        /// </summary>
        /// <param name="query">The string to search.</param>
        public void Search(string query)
        {
            searchTextBox.Current.Value = query;
        }

        /// <summary>
        /// Set the query to the search text box.
        /// </summary>
        /// <param name="query">The string to search.</param>
        public void AddToSearch(string query)
        {
            string existingQuery = searchTextBox.Current.Value;

            if (existingQuery.Contains(query))
                return;

            searchTextBox.Current.Value = string.IsNullOrWhiteSpace(existingQuery)
                ? query
                : string.Join(' ', existingQuery.Trim(), query);
        }

        protected override void PopIn()
        {
            this.MoveToX(0, SongSelect.ENTER_DURATION, Easing.OutQuint)
                .FadeIn(SongSelect.ENTER_DURATION / 3, Easing.In);
        }

        protected override void PopOut()
        {
            this.MoveToX(150, SongSelect.ENTER_DURATION, Easing.OutQuint)
                .FadeOut(SongSelect.ENTER_DURATION / 3, Easing.In);
        }

        internal partial class SongSelectSearchTextBox : ShearedFilterTextBox
        {
            public IBindable<BeatmapSetInfo?> ScopedBeatmapSet { get; } = new Bindable<BeatmapSetInfo?>();

            protected override InnerSearchTextBox CreateInnerTextBox() => new InnerTextBox
            {
                ScopedBeatmapSet = { BindTarget = ScopedBeatmapSet },
            };

            private partial class InnerTextBox : InnerFilterTextBox
            {
                public IBindable<BeatmapSetInfo?> ScopedBeatmapSet { get; } = new Bindable<BeatmapSetInfo?>();

                public override bool HandleLeftRightArrows => false;

                public override bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
                {
                    if (e.Action == GlobalAction.Back && ScopedBeatmapSet.Value != null)
                        return false;

                    return base.OnPressed(e);
                }

                public override bool OnPressed(KeyBindingPressEvent<PlatformAction> e)
                {
                    // Conflicts with default group navigation keys (shift-left shift-right).
                    if (e.Action == PlatformAction.SelectBackwardChar || e.Action == PlatformAction.SelectForwardChar)
                        return false;

                    // the "cut" platform key binding (shift-delete) conflicts with the beatmap deletion action.
                    if (e.Action == PlatformAction.Cut && e.ShiftPressed && e.CurrentState.Keyboard.Keys.IsPressed(Key.Delete))
                        return false;

                    return base.OnPressed(e);
                }
            }
        }

        private partial class GroupModeDropdown : ShearedDropdown<GroupModeDropdownItem>
        {
            [Resolved]
            private IBindable<RulesetInfo> ruleset { get; set; } = null!;

            private Bindable<GroupMode> configGroupMode { get; } = new Bindable<GroupMode>();

            public GroupModeDropdown(LocalisableString label)
                : base(label)
            {
            }

            [BackgroundDependencyLoader]
            private void load(OsuConfigManager config)
            {
                config.BindWith(OsuSetting.SongSelectGroupMode, configGroupMode);
            }

            protected override void LoadAsyncComplete()
            {
                // Bindings set up intentionally in `LoadAsyncComplete()` rather than `LoadComplete()` as normal
                // to avoid double-filter on entering song select with the "variant" group mode engaged.
                ruleset.BindValueChanged(_ =>
                {
                    updateAvailableItems();
                    updateCurrentFromConfig();
                }, true);
                configGroupMode.BindValueChanged(_ => updateCurrentFromConfig());
                Current.BindValueChanged(currentChanged);

                // Ordering important - base call must run *after* the above bindings
                // because the bindings set up `Items`, and the base call is responsible for calling `GenerateItemText()`.
                base.LoadAsyncComplete();
            }

            private void updateAvailableItems()
            {
                var rulesetInstance = ruleset.Value.CreateInstance();
                var items = new List<GroupModeDropdownItem>();

                foreach (var item in Enum.GetValues<GroupMode>())
                {
                    switch (item)
                    {
                        default:
                            items.Add(new GroupModeDropdownItem(item, item.GetLocalisableDescription()));
                            break;

                        case GroupMode.Variant:
                            if (rulesetInstance.GameplayVariants.Count() <= 1)
                                break;

                            items.Add(new GroupModeDropdownItem(GroupMode.Variant, rulesetInstance.VariantDescription));
                            break;
                    }
                }

                Items = items.ToArray();
            }

            private bool synchronisingBindables;

            private void updateCurrentFromConfig()
            {
                if (synchronisingBindables)
                    return;

                synchronisingBindables = true;
                // Only rulesets that actually have variants expose and support the "variant" grouping mode.
                // If it's missing, default to no grouping.
                Current.Value = Items.SingleOrDefault(i => i.Value == configGroupMode.Value) ?? Items.Single(i => i.Value == GroupMode.None);
                synchronisingBindables = false;
            }

            private void currentChanged(ValueChangedEvent<GroupModeDropdownItem> current)
            {
                if (synchronisingBindables)
                    return;

                // Only rulesets that actually have variants expose and support the "variant" grouping mode.
                // If it's missing, code above will revert to no grouping, which also incurs a `Current` change.
                // However, for better user experience, don't write the new value out to config in this scenario
                // so that the variant grouping is re-engaged on switching to a ruleset that has variant support
                // (this also persists across game restarts).
                if (current.OldValue.Value == GroupMode.Variant && Items.All(i => i.Value != GroupMode.Variant))
                    return;

                synchronisingBindables = true;
                configGroupMode.Value = current.NewValue.Value;
                synchronisingBindables = false;
            }

            protected override LocalisableString GenerateItemText(GroupModeDropdownItem item) => item.Text;
        }

        private record GroupModeDropdownItem(GroupMode Value, LocalisableString Text);

        /// <summary>
        /// oily: a see-through button over a button painted in the skin's picture (stable's space, from the screen's right edge).
        /// </summary>
        private partial class StableSkinButton : OsuClickableContainer
        {
            public StableSkinButton(float x, float y, float width, float height, Action action)
            {
                Anchor = Anchor.TopRight;
                Origin = Anchor.TopLeft;
                Position = new Vector2(x, y);
                Size = new Vector2(width, height);
                Action = action;
            }
        }
    }
}
