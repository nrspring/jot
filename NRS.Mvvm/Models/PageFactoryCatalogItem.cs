using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace NRS.Mvvm.Models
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
    }
}
