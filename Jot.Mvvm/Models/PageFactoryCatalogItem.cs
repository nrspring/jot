using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Jot.Mvvm.Models
{
    public partial class PageFactoryCatalogItem : ObservableObject
    {
        [ObservableProperty]
        private string? title;
        [ObservableProperty]
        private string? shortTitle;
        [ObservableProperty]
        private string? name;
        [ObservableProperty]
        private bool isCurrent;

        /// <summary>The section heading to show above this item. Set only on the first item of a section.</summary>
        [ObservableProperty]
        private string? groupHeader;

        /// <summary>False when the menu item is only a marker: it shows where the user is but can't be clicked.</summary>
        [ObservableProperty]
        private bool isNavigable = true;

        /// <summary>A line shown beneath the title, such as the name of what is open on that page.</summary>
        [ObservableProperty]
        private string? subLabel;
    }
}
