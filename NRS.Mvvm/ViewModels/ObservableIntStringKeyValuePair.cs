using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;
using System.Text;

namespace NRS.Mvvm.ViewModels
{
    public partial class ObservableIntStringKeyValuePair : ObservableObject
    {
        [ObservableProperty]
        private int key;
        [ObservableProperty]
        private string? value;

        public ObservableIntStringKeyValuePair()
        {

        }

        public ObservableIntStringKeyValuePair(int key, string? value)
        {
            this.key = key;
            this.value = value;
        }
    }
}
