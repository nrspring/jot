using Avalonia.Controls;
using Jot.Mvvm.ViewModels;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Jot.Mvvm.Models
{
    public class PageFactoryItem
    {
        public required string Name { get; set; }
        public required PageViewModel PageViewModel { get; set; }
        public required Control Control { get; set; }

    }
}
