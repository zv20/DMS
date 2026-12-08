using L = DMS.Services.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using DMS.Models;
using DMS.Services;
using System.Collections.ObjectModel;
using Microsoft.UI.Text;

namespace DMS.Views;

public sealed partial class RecipesPage : Page, IUnsavedEditor
{
    private readonly DatabaseService _database;
    private int _pageGeneration;
    private readonly List<RecipeItemViewModel> _recipes = new();
    private List<RecipeItemViewModel> _filteredRecipes = new();
    private bool _filtersReady;
    private bool _sortAscending = true;
    private bool _editorDirty;
    private bool _openingEditor;
    private bool _savingEditor;
    private bool _confirmingDiscard;
    private int _toolbarLayout = -1;
    private int? _editingRecipeId;
    private List<MealCategory> _mealCategories = MealCategory.Defaults();

    public RecipesPage()
    {
        this.InitializeComponent();
        _database = App.Services.GetRequiredService<DatabaseService>();
        CategoryFilter.Items.Add(new ComboBoxItem { Tag = "", Content = L.Get("RecipeAllCategories") });
        foreach (var sort in new[] { ("name", "RecipeSortName"), ("category", "RecipeSortCategory"), ("portion", "RecipeSortPortion"), ("allergens", "RecipeSortAllergens") })
            SortField.Items.Add(new ComboBoxItem { Tag = sort.Item1, Content = L.Get(sort.Item2) });
        CategoryFilter.SelectedIndex = SortField.SelectedIndex = 0;
        _filtersReady = true;
        SizeChanged += (_, _) => { if (RecipeEditor.Visibility == Visibility.Visible) ResizeEditor(); };
        Loaded += RecipesPage_Loaded;
    }

    private async void RecipesPage_Loaded(object sender, RoutedEventArgs e)
    {
        RecipesListView.ItemsSource = _filteredRecipes;
        UpdateRecipeSelection();
        try { await LoadRecipesAsync(); }
        catch (Exception ex) { App.Logger.LogError(ex, "Failed to load recipes"); SetPageStatus("DataLoadFailed"); }
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        // Detach realized rows and their event handlers before leaving the page.
        _pageGeneration++;
        HideRecipeEditor();
        RecipesListView.ItemsSource = null;
        _filteredRecipes.Clear();
        _recipes.Clear();
        base.OnNavigatedFrom(e);
    }

    private void SetPageStatus(string? key) => CatalogPageState.SetStatus(PageStatus, key);

    private void RecipeToolbar_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var layout = e.NewSize.Width < 500 ? 2 : e.NewSize.Width < 800 ? 1 : 0;
        if (_toolbarLayout == layout) return;
        _toolbarLayout = layout;
        RecipeToolbar.RowDefinitions.Clear();
        for (var row = 0; row <= layout; row++) RecipeToolbar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        Grid.SetRow(AddRecipeButton, 0); Grid.SetColumn(AddRecipeButton, 0); Grid.SetColumnSpan(AddRecipeButton, 1);
        Grid.SetRow(SearchBox, 0); Grid.SetColumn(SearchBox, 1); Grid.SetColumnSpan(SearchBox, layout == 0 ? 1 : 4);
        if (layout == 0)
        {
            CategoryFilter.Width = 200;
            SortField.Width = 160;
            Grid.SetRow(CategoryFilter, 0); Grid.SetColumn(CategoryFilter, 2); Grid.SetColumnSpan(CategoryFilter, 1);
            Grid.SetRow(SortField, 0); Grid.SetColumn(SortField, 3); Grid.SetColumnSpan(SortField, 1);
            Grid.SetRow(SortDirectionButton, 0); Grid.SetColumn(SortDirectionButton, 4); Grid.SetColumnSpan(SortDirectionButton, 1);
            return;
        }

        CategoryFilter.Width = SortField.Width = double.NaN;
        Grid.SetRow(CategoryFilter, 1); Grid.SetColumn(CategoryFilter, 0); Grid.SetColumnSpan(CategoryFilter, layout == 1 ? 2 : 5);
        Grid.SetRow(SortField, layout == 1 ? 1 : 2); Grid.SetColumn(SortField, layout == 1 ? 2 : 0); Grid.SetColumnSpan(SortField, layout == 1 ? 2 : 4);
        Grid.SetRow(SortDirectionButton, layout == 1 ? 1 : 2); Grid.SetColumn(SortDirectionButton, 4); Grid.SetColumnSpan(SortDirectionButton, 1);
    }

    private async Task LoadRecipesAsync()
    {
        var generation = _pageGeneration;
        var categories = (await _database.GetSettingsAsync())?.MealCategories ?? MealCategory.Defaults();
        var recipes = await _database.GetAllRecipesAsync();
        var allergens = await _database.GetAllAllergensAsync();
        if (generation != _pageGeneration) return;
        _mealCategories = categories;
        var selectedCategory = (CategoryFilter.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
        _filtersReady = false;
        CategoryFilter.Items.Clear();
        CategoryFilter.Items.Add(new ComboBoxItem { Tag = "", Content = L.Get("RecipeAllCategories") });
        foreach (var category in categories) CategoryFilter.Items.Add(new ComboBoxItem { Tag = category.Id, Content = L.Category(category) });
        CategoryFilter.SelectedItem = CategoryFilter.Items.Cast<ComboBoxItem>().FirstOrDefault(item => string.Equals(item.Tag as string, selectedCategory, StringComparison.OrdinalIgnoreCase)) ?? CategoryFilter.Items[0];
        _filtersReady = true;
        var allergenIcons = AllergenDisplay.BuildIconLookup(allergens);
        _recipes.Clear();
        foreach (var recipe in recipes)
        {
            _recipes.Add(new RecipeItemViewModel(recipe) { CategoryDisplay = categories.FirstOrDefault(category => string.Equals(category.Id, recipe.Category, StringComparison.OrdinalIgnoreCase)) is { } found ? L.Category(found) : L.Category(recipe.Category), AllergenIcons = allergenIcons });
        }
        ApplyFilter();
        SetPageStatus(null);
        PerformancePageSignal.AfterRender(this, "recipes", _filteredRecipes.Count);
    }

    private void ApplyFilter()
    {
        if (!_filtersReady) return;
        var query = SearchBox.Text?.Trim() ?? "";
        var category = (CategoryFilter.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
        var sort = (SortField.SelectedItem as ComboBoxItem)?.Tag as string ?? "name";
        _filteredRecipes = CatalogFilter.Recipes(_recipes, query, category, sort, _sortAscending);
        RecipesListView.ItemsSource = _filteredRecipes;
        UpdateRecipeSelection();
        CatalogPageState.UpdateEmptyState(_recipes.Count, _filteredRecipes.Count, RecipesListView, EmptyStatePanel,
            EmptyStateTitle, EmptyStateHint, ClearSearchButton, "String_Text_No_recipes_yet_0e52a2", "RecipeNoMatches");
    }

    private void ClearSearch_Click(object sender, RoutedEventArgs e)
    {
        SearchBox.Text = "";
        CategoryFilter.SelectedIndex = 0;
    }

    private void TryApplyFilter()
    {
        try { ApplyFilter(); }
        catch (Exception ex) { App.Logger.LogError(ex, "Failed to filter list on {Page}", GetType().Name); SetPageStatus("DataFilterFailed"); }
    }

    private void SearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        TryApplyFilter();
    }

    private void Filter_SelectionChanged(object sender, SelectionChangedEventArgs e) => TryApplyFilter();
    private void SortDirection_Click(object sender, RoutedEventArgs e)
    {
        _sortAscending = !_sortAscending;
        SortDirectionButton.Content = _sortAscending ? "↑" : "↓";
        TryApplyFilter();
    }

    private async void AddRecipeButton_Click(object sender, RoutedEventArgs e)
    {
        await OpenRecipeEditorAsync(null);
    }

    private async void RecipesListView_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is RecipeItemViewModel recipe)
        {
            await OpenRecipeEditorAsync(recipe);
        }
    }

    private async void EditRecipeButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is int id)
        {
            var recipe = _recipes.FirstOrDefault(r => r.Id == id);
            if (recipe != null) await OpenRecipeEditorAsync(recipe);
        }
    }

    private async void DeleteRecipeButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: int id } button || !button.IsEnabled) return;
        button.IsEnabled = false;
        try
        {
            if (!await EditorDialogs.ConfirmAsync(XamlRoot, L.Get("Text_Delete_Recipe_f011c8"),
                L.Get("Text_Are_you_sure_you_want_to_delete_this_recipe_dd1450"), "String_Text_Delete_f6fdbe")) return;
            if (_editingRecipeId == id && (_savingEditor || _openingEditor || !await ConfirmDiscardAsync())) return;
            try { await _database.DeleteRecipeAsync(id); }
            catch (RecipeInUseException ex)
            {
                App.Logger.LogWarning(ex, "Recipe {Id} could not be deleted because it is in use", id);
                var blocked = new ContentDialog { Title = L.Get("Text_Recipe_is_in_use_d1249f"), Content = L.Get("DataRecipeInUse"),
                    CloseButtonText = L.Get("Text_OK_9ce3bd"), XamlRoot = XamlRoot };
                await blocked.ShowAsync();
                return;
            }
            catch (Exception ex) { App.Logger.LogError(ex, "Failed to delete recipe {Id}", id); SetPageStatus("DataDeleteFailed"); return; }
            if (_editingRecipeId == id) HideRecipeEditor();
            try { await LoadRecipesAsync(); }
            catch (Exception ex) { App.Logger.LogError(ex, "Deleted recipe {Id} but refresh failed", id); SetPageStatus("DataDeletedRefreshFailed"); }
        }
        catch (Exception ex) { App.Logger.LogError(ex, "Failed to confirm recipe deletion"); SetPageStatus("DataDialogFailed"); }
        finally { button.IsEnabled = true; }
    }

    private async void EditorClose_Click(object sender, RoutedEventArgs e)
    {
        try { if (!_savingEditor && !_openingEditor && await ConfirmDiscardAsync()) HideRecipeEditor(); }
        catch (Exception ex) { App.Logger.LogError(ex, "Failed to close recipe editor"); EditorStatus.Text = L.Get("DataDialogFailed"); }
    }

    private async Task<bool> ConfirmDiscardAsync()
    {
        if (!_editorDirty) return true;
        if (_confirmingDiscard) return false;
        _confirmingDiscard = true;
        try
        {
            return await EditorDialogs.ConfirmDiscardAsync(XamlRoot, "RecipeDiscardMessage");
        }
        finally { _confirmingDiscard = false; }
    }

    private void ResizeEditor() => EditorColumn.Width = new GridLength(Math.Min(420, Math.Max(220, ActualWidth * 0.55)));

    public async Task<bool> CanLeaveAsync()
    {
        if (_savingEditor || _openingEditor || _confirmingDiscard) return false;
        return await ConfirmDiscardAsync();
    }

    private void HideRecipeEditor()
    {
        RecipeEditor.Visibility = Visibility.Collapsed;
        EditorColumn.Width = new GridLength(0);
        EditorContent.Children.Clear();
        _saveRecipe = null;
        _editingRecipeId = null;
        UpdateRecipeSelection();
        _editorDirty = false;
    }

    private void UpdateRecipeSelection()
    {
        var selected = _filteredRecipes.FirstOrDefault(recipe => recipe.Id == _editingRecipeId);
        if (!ReferenceEquals(RecipesListView.SelectedItem, selected)) RecipesListView.SelectedItem = selected;
    }

    private void RecipesListView_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateRecipeSelection();

    private async Task OpenRecipeEditorAsync(RecipeItemViewModel? existingRecipe)
    {
        if (_openingEditor || _savingEditor) return;
        _openingEditor = true;
        try
        {
        if (!await ConfirmDiscardAsync()) return;
        var isEditing = existingRecipe != null;
        var recipe = existingRecipe?.ToRecipe() ?? new Recipe();
        var availableIngredients = await _database.GetAllIngredientsAsync();
        var availableAllergens = await _database.GetAllAllergensAsync();
        EditorContent.Children.Clear();
        EditorStatus.Text = "";
        EditorTitle.Text = isEditing ? L.Get("Text_Edit_Recipe_838f93") : L.Get("Text_Add_Recipe_aa1d63");
        EditorSaveButton.Content = L.Get("Text_Save_efc007");
        EditorCancelButton.Content = L.Get("Text_Cancel_77dfd2");
        ToolTipService.SetToolTip(EditorCloseButton, L.Get("RecipeCloseEditor"));
        var panel = EditorContent;

        // Name
        var nameBox = new TextBox { Header = L.Get("Text_Name_d145bb"), Text = recipe.Name, PlaceholderText = L.Get("Text_Recipe_name_bcb84d") };
        panel.Children.Add(nameBox);
        var duplicateWarning = new TextBlock { Text = L.Get("DuplicateRecipeWarning"), TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        panel.Children.Add(duplicateWarning);
        void UpdateDuplicateWarning() => duplicateWarning.Visibility = CatalogPageState.HasDuplicateName(nameBox.Text, _recipes.Where(item => item.Id != recipe.Id).Select(item => item.Name)) ? Visibility.Visible : Visibility.Collapsed;
        nameBox.TextChanged += (_, _) => UpdateDuplicateWarning();
        UpdateDuplicateWarning();

        // Category
        var categoryBox = new ComboBox { Header = L.Get("Text_Category_a3c686"), PlaceholderText = L.Get("Text_Select_category_a2a5ca") };
        foreach (var category in _mealCategories)
            categoryBox.Items.Add(new ComboBoxItem { Tag = category.Id, Content = L.Category(category) });
        var currentCategory = categoryBox.Items.Cast<ComboBoxItem>().FirstOrDefault(item =>
            string.Equals((string)item.Tag, recipe.Category, StringComparison.OrdinalIgnoreCase));
        if (currentCategory == null && !string.IsNullOrWhiteSpace(recipe.Category))
        {
            // Keep custom categories until the user explicitly changes them.
            currentCategory = new ComboBoxItem { Tag = recipe.Category, Content = recipe.Category };
            categoryBox.Items.Add(currentCategory);
        }
        categoryBox.SelectedItem = currentCategory ?? categoryBox.Items[0];
        panel.Children.Add(categoryBox);

        // Portion Size
        var portionValue = double.TryParse(System.Text.RegularExpressions.Regex.Match(recipe.PortionSize ?? "", @"\d+(?:[\.,]\d+)?").Value.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsedPortion) ? parsedPortion : 0;
        var portionBox = new NumberBox { Header = L.Get("Text_Portion_Size_4c79c6"), Value = portionValue, Minimum = 0, Maximum = 10000, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact };
        panel.Children.Add(portionBox);

        // Calories
        var caloriesBox = new NumberBox { Header = L.Get("Text_Calories_3e62ec"), Value = recipe.Calories, Minimum = 0, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline };
        panel.Children.Add(caloriesBox);

        // Instructions
        var instructionsBox = new TextBox { Header = L.Get("Text_Instructions_ed58f2"), Text = recipe.Instructions, PlaceholderText = L.Get("Text_Cooking_steps_c3f1dd"), AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 100 };
        panel.Children.Add(instructionsBox);

        // Ingredients: inline results plus removable wrapping chips. The list
        // reserves layout space instead of covering selected ingredients.
        var selectedIngredients = new ObservableCollection<string>(recipe.Ingredients);
        var ingredientByName = availableIngredients.GroupBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        var manualAllergens = (recipe.AdditionalAllergens ?? recipe.Allergens)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var selectedAllergens = new ObservableCollection<string>();
        var inheritedChips = new WrappingPanel { HorizontalAlignment = HorizontalAlignment.Stretch };
        var additionalChips = new WrappingPanel { HorizontalAlignment = HorizontalAlignment.Stretch };
        void RebuildAllergensFromIngredients()
        {
            selectedAllergens.Clear();
            inheritedChips.Children.Clear();
            additionalChips.Children.Clear();
            var inherited = selectedIngredients
                .SelectMany(name => ingredientByName.TryGetValue(name, out var item) ? item.Allergens : [])
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var allergen in inherited)
            {
                selectedAllergens.Add(allergen);
                var chip = new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 6, 6), Child = new TextBlock { Text = L.Allergen(allergen) } };
                ToolTipService.SetToolTip(chip, L.Get("AllergenFromIngredient"));
                inheritedChips.Children.Add(chip);
            }
            foreach (var allergen in manualAllergens)
            {
                if (!inherited.Contains(allergen)) selectedAllergens.Add(allergen);
                var chip = new Button { Content = $"{L.Allergen(allergen)}  ✕", CornerRadius = new CornerRadius(14), Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 6, 6) };
                var label = L.Format("RemoveAllergen", L.Allergen(allergen));
                ToolTipService.SetToolTip(chip, label);
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(chip, label);
                chip.Click += (_, _) => { manualAllergens.Remove(allergen); RebuildAllergensFromIngredients(); };
                additionalChips.Children.Add(chip);
            }
        }
        RebuildAllergensFromIngredients();
        var ingredientsLabel = new TextBlock { Text = L.Get("Text_Ingredients_f9e84e"), FontSize = AppearanceService.ScaleFontSize(14), FontWeight = FontWeights.SemiBold };
        panel.Children.Add(ingredientsLabel);
        var ingredientChips = new WrappingPanel { HorizontalAlignment = HorizontalAlignment.Stretch };
        var ingredientSearch = new TextBox { PlaceholderText = L.Get("String_Text_Search_ingredients_540992") };
        var addIngredientButton = new Button { Content = new SymbolIcon(Symbol.Add), MinWidth = 40 };
        ToolTipService.SetToolTip(addIngredientButton, L.Get("Text_Add_Ingredient_73b214"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(addIngredientButton, L.Get("Text_Add_Ingredient_73b214"));
        var ingredientInput = new Grid { ColumnSpacing = 6 };
        ingredientInput.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ingredientInput.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ingredientInput.Children.Add(ingredientSearch);
        Grid.SetColumn(addIngredientButton, 1);
        ingredientInput.Children.Add(addIngredientButton);
        var ingredientSuggestionItems = new StackPanel { Spacing = 2 };
        var ingredientSuggestionPanel = new Border
        {
            BorderBrush = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["DmsAccentBrush"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Child = new ScrollViewer
            {
                Content = ingredientSuggestionItems,
                MaxHeight = 176,
                HorizontalScrollMode = ScrollMode.Disabled,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                VerticalScrollMode = ScrollMode.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            },
            Visibility = Visibility.Collapsed
        };
        List<string> MatchingIngredients() => IngredientPicker.Search(availableIngredients, selectedIngredients, ingredientSearch.Text);
        void UpdateIngredientSuggestions()
        {
            var matches = MatchingIngredients();
            ingredientSuggestionItems.Children.Clear();
            foreach (var name in matches)
            {
                var option = new Button
                {
                    Content = name,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Padding = new Thickness(10, 6, 10, 6)
                };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(option, name);
                option.Click += (_, _) => ChooseIngredient(name);
                ingredientSuggestionItems.Children.Add(option);
            }
            ingredientSuggestionPanel.Visibility = matches.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        void ChooseIngredient(string name)
        {
            if (selectedIngredients.Contains(name, StringComparer.OrdinalIgnoreCase)) return;
            selectedIngredients.Add(name);
            AddIngredientChip(name);
            RebuildAllergensFromIngredients();
            ingredientSearch.Text = "";
            UpdateIngredientSuggestions();
        }
        async Task AddIngredientAsync()
        {
            Ingredient? addedIngredient = null;
            var nameBox = new TextBox { Header = L.Get("Text_Name_d145bb"), PlaceholderText = L.Get("Text_Ingredient_name_6f2b4d") };
            var selectedIngredientAllergens = new ObservableCollection<string>();
            var allergenSearch = new AutoSuggestBox
            {
                Header = L.Get("Text_Allergens_537261"),
                PlaceholderText = L.Get("String_Text_Search_allergens_c1743a"),
                QueryIcon = new SymbolIcon(Symbol.Find),
                DisplayMemberPath = "DisplayName",
                TextMemberPath = "DisplayName"
            };
            var allergenChips = new WrappingPanel { HorizontalAlignment = HorizontalAlignment.Stretch };
            void RebuildAllergenChips()
            {
                allergenChips.Children.Clear();
                foreach (var allergenName in selectedIngredientAllergens)
                {
                    var chip = new Button { Content = $"{L.Allergen(allergenName)}  ✕", CornerRadius = new CornerRadius(14), Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 6, 6) };
                    chip.Click += (_, _) => selectedIngredientAllergens.Remove(allergenName);
                    allergenChips.Children.Add(chip);
                }
            }
            SearchPicker.Attach(allergenSearch, query => availableAllergens
                .Where(item => !selectedIngredientAllergens.Contains(item.Name, StringComparer.OrdinalIgnoreCase) &&
                    (query.Length == 0 || item.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || item.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)))
                .ToList());
            allergenSearch.SuggestionChosen += (_, args) =>
            {
                if (args.SelectedItem is Allergen allergen && !selectedIngredientAllergens.Contains(allergen.Name, StringComparer.OrdinalIgnoreCase)) selectedIngredientAllergens.Add(allergen.Name);
                SearchPicker.ClearAfterSelection(allergenSearch);
            };
            selectedIngredientAllergens.CollectionChanged += (_, _) => RebuildAllergenChips();

            var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
            var content = new StackPanel { Spacing = 10 };
            content.Children.Add(nameBox);
            content.Children.Add(allergenSearch);
            content.Children.Add(allergenChips);
            content.Children.Add(error);
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = L.Get("Text_Add_Ingredient_73b214"),
                Content = content,
                PrimaryButtonText = L.Get("Text_Save_efc007"),
                CloseButtonText = L.Get("Text_Cancel_77dfd2"),
                DefaultButton = ContentDialogButton.Primary
            };
            dialog.PrimaryButtonClick += async (_, args) =>
            {
                var deferral = args.GetDeferral();
                try
                {
                    var name = nameBox.Text.Trim();
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        args.Cancel = true;
                        error.Text = L.Get("Text_Ingredient_name_is_required_468003");
                        error.Visibility = Visibility.Visible;
                        return;
                    }
                    if (availableIngredients.Any(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase)))
                    {
                        args.Cancel = true;
                        error.Text = L.Get("DuplicateIngredientError");
                        error.Visibility = Visibility.Visible;
                        return;
                    }
                    addedIngredient = new Ingredient { Name = name, Allergens = selectedIngredientAllergens.ToList() };
                    addedIngredient.Id = await _database.SaveIngredientAsync(addedIngredient);
                }
                catch (Exception ex)
                {
                    App.Logger.LogError(ex, "Could not add ingredient from the recipe editor");
                    args.Cancel = true;
                    error.Text = L.Get("DataSaveFailed");
                    error.Visibility = Visibility.Visible;
                }
                finally { deferral.Complete(); }
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary || addedIngredient == null) return;
            availableIngredients.Add(addedIngredient);
            ingredientByName[addedIngredient.Name] = addedIngredient;
            ChooseIngredient(addedIngredient.Name);
        }
        void AddIngredientChip(string name)
        {
            var label = new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 260 };
            var remove = new TextBlock { Text = "✕", Opacity = 0, VerticalAlignment = VerticalAlignment.Center, FontSize = 11 };
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 };
            content.Children.Add(label);
            content.Children.Add(remove);
            var chip = new Button { Content = content, CornerRadius = new CornerRadius(14), Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 6, 6) };
            var description = L.Format("RecipeRemoveIngredient", name);
            ToolTipService.SetToolTip(chip, description);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(chip, description);
            bool hovering = false;
            void UpdateRemoveIndicator() => remove.Opacity = hovering || chip.FocusState != FocusState.Unfocused ? 1 : 0;
            chip.PointerEntered += (_, _) => { hovering = true; UpdateRemoveIndicator(); };
            chip.PointerExited += (_, _) => { hovering = false; UpdateRemoveIndicator(); };
            chip.GotFocus += (_, _) => UpdateRemoveIndicator();
            chip.LostFocus += (_, _) => UpdateRemoveIndicator();
            chip.Click += (_, _) =>
            {
                selectedIngredients.Remove(name);
                ingredientChips.Children.Remove(chip);
                RebuildAllergensFromIngredients();
                UpdateIngredientSuggestions();
            };
            ingredientChips.Children.Add(chip);
        }
        foreach (var ingredientName in selectedIngredients) AddIngredientChip(ingredientName);
        addIngredientButton.Click += async (_, _) => await AddIngredientAsync();
        ingredientSearch.GotFocus += (_, _) => UpdateIngredientSuggestions();
        ingredientSearch.TextChanged += (_, _) => UpdateIngredientSuggestions();
        ingredientSearch.KeyDown += (_, args) =>
        {
            if (args.Key == Windows.System.VirtualKey.Enter && MatchingIngredients().FirstOrDefault() is { } name)
            {
                args.Handled = true;
                ChooseIngredient(name);
            }
        };
        panel.Children.Add(ingredientInput);
        panel.Children.Add(ingredientSuggestionPanel);
        panel.Children.Add(ingredientChips);

        // Allergens: searchable dropdown plus removable selected list.
        panel.Children.Add(new TextBlock { Text = L.Get("RecipeInheritedAllergens"), FontSize = AppearanceService.ScaleFontSize(14), FontWeight = FontWeights.SemiBold });
        panel.Children.Add(inheritedChips);
        panel.Children.Add(new TextBlock { Text = L.Get("RecipeAdditionalAllergens"), FontSize = AppearanceService.ScaleFontSize(14), FontWeight = FontWeights.SemiBold });
        var allergenSearch = new AutoSuggestBox { PlaceholderText = L.Get("String_Text_Search_allergens_c1743a"), QueryIcon = new SymbolIcon(Symbol.Find) };
        allergenSearch.DisplayMemberPath = "DisplayName";
        allergenSearch.TextMemberPath = "DisplayName";
        SearchPicker.Attach(allergenSearch, query => availableAllergens
            .Where(item => !manualAllergens.Contains(item.Name) && (string.IsNullOrWhiteSpace(query) || item.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || item.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)))
            .ToList());
        allergenSearch.SuggestionChosen += (sender, args) =>
        {
            if (args.SelectedItem is Allergen allergen)
            {
                manualAllergens.Add(allergen.Name);
                RebuildAllergensFromIngredients();
            }
            SearchPicker.ClearAfterSelection(allergenSearch);
        };
        panel.Children.Add(allergenSearch);
        panel.Children.Add(additionalChips);

        _editingRecipeId = isEditing ? recipe.Id : null;
        UpdateRecipeSelection();
        _editorDirty = false;
        nameBox.TextChanged += (_, _) => _editorDirty = true;
        categoryBox.SelectionChanged += (_, _) => _editorDirty = true;
        portionBox.ValueChanged += (_, _) => _editorDirty = true;
        caloriesBox.ValueChanged += (_, _) => _editorDirty = true;
        instructionsBox.TextChanged += (_, _) => _editorDirty = true;
        selectedIngredients.CollectionChanged += (_, _) => _editorDirty = true;
        selectedAllergens.CollectionChanged += (_, _) => _editorDirty = true;

        // Replace the previous editor's save handler when switching recipes.
        EditorSaveButton.Click -= EditorSave_Click;
        _saveRecipe = async () =>
        {
            if (string.IsNullOrWhiteSpace(nameBox.Text))
            {
                EditorStatus.Text = L.Get("Text_Recipe_name_is_required_75e015");
                nameBox.Focus(FocusState.Programmatic);
                return;
            }

            recipe.Name = nameBox.Text.Trim();
            recipe.Category = (categoryBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "other";
            recipe.PortionSize = double.IsFinite(portionBox.Value) && portionBox.Value > 0 ? $"{portionBox.Value:0.##}g" : "";
            recipe.Calories = double.IsFinite(caloriesBox.Value) ? (int)caloriesBox.Value : 0;
            recipe.Instructions = instructionsBox.Text?.Trim() ?? "";
            recipe.Ingredients = selectedIngredients.ToList();
            recipe.Allergens = selectedAllergens.ToList();
            recipe.AdditionalAllergens = manualAllergens.ToList();

            recipe.Id = await _database.SaveRecipeAsync(recipe);
            _editorDirty = false;
            try { await LoadRecipesAsync(); }
            catch (Exception ex) { App.Logger.LogError(ex, "Saved recipe but refresh failed"); SetPageStatus("DataSavedRefreshFailed"); }
            HideRecipeEditor();
        };
        EditorSaveButton.Click += EditorSave_Click;
        ResizeEditor();
        RecipeEditor.Visibility = Visibility.Visible;
        nameBox.Focus(FocusState.Programmatic);
        }
        catch (Exception ex)
        {
            App.Logger.LogError(ex, "Failed to open recipe editor");
            EditorStatus.Text = L.Get("DataEditorOpenFailed");
            ResizeEditor();
            RecipeEditor.Visibility = Visibility.Visible;
        }
        finally { _openingEditor = false; }
    }

    private Func<Task>? _saveRecipe;

    private async void EditorSave_Click(object sender, RoutedEventArgs e)
    {
        if (_savingEditor || _openingEditor || _confirmingDiscard || _saveRecipe == null) return;
        _savingEditor = true;
        EditorSaveButton.IsEnabled = EditorCancelButton.IsEnabled = EditorCloseButton.IsEnabled = false;
        try { await _saveRecipe(); }
        catch (Exception ex) { App.Logger.LogError(ex, "Failed to save recipe"); EditorStatus.Text = L.Get("DataSaveFailed"); }
        finally
        {
            EditorSaveButton.IsEnabled = EditorCancelButton.IsEnabled = EditorCloseButton.IsEnabled = true;
            _savingEditor = false;
        }
    }
}

public class RecipeItemViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Category { get; set; } = "other";
    public string CategoryDisplay { get; set; } = "";
    public string PortionSize { get; set; } = "";
    public int Calories { get; set; }
    public string Instructions { get; set; } = "";
    public List<string> Ingredients { get; set; } = new();
    public List<string> Allergens { get; set; } = new();
    public List<string>? AdditionalAllergens { get; set; }
    public IReadOnlyDictionary<string, string> AllergenIcons { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public string PortionDisplay => string.IsNullOrEmpty(PortionSize) ? "" : $"🍽️ {PortionSize}";
    public string CaloriesDisplay => Calories > 0 ? "🔥 " + L.Format("MenuEnergyKcal", Calories) : "";
    public string IngredientsDisplay => Ingredients.Count == 0 ? "" : $"{L.Get("Text_Ingredients_f9e84e")}: {string.Join(", ", Ingredients)}";
    public string AllergensDisplay => AllergenDisplay.FormatList(Allergens, AllergenIcons);

    public RecipeItemViewModel() { }

    public RecipeItemViewModel(Recipe recipe)
    {
        Id = recipe.Id;
        Name = recipe.Name;
        Category = recipe.Category;
        CategoryDisplay = L.Category(recipe.Category);
        PortionSize = recipe.PortionSize;
        Calories = recipe.Calories;
        Instructions = recipe.Instructions;
        Ingredients = recipe.Ingredients;
        Allergens = recipe.Allergens;
        AdditionalAllergens = recipe.AdditionalAllergens;
    }

    public Recipe ToRecipe()
    {
        return new Recipe
        {
            Id = Id,
            Name = Name,
            Category = Category,
            PortionSize = PortionSize,
            Calories = Calories,
            Instructions = Instructions,
            Ingredients = Ingredients,
            Allergens = Allergens,
            AdditionalAllergens = AdditionalAllergens
        };
    }

}
