using CommunityToolkit.Mvvm.ComponentModel;
using NRS.Mvvm.Interfaces;
using NRS.Mvvm.Support.Constants;
using NRS.Mvvm.Validation;
using NRS.Validation;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace NRS.Mvvm.DTO;

public abstract partial class DtoBase<TDto, TEntity> : ObservableObject, IDtoBase
{
    [ObservableProperty]
    [JsonIgnore]
    private bool hasChanges;

    [ObservableProperty]
    [JsonIgnore]
    private bool hasErrors;

    [ObservableProperty]
    [JsonIgnore]
    private bool isSaveEnabled;

    [ObservableProperty]
    [JsonIgnore]
    private bool isDeleteEnabled;

    [ObservableProperty]
    [JsonIgnore]
    private bool isNew;

    [ObservableProperty]
    [JsonIgnore]
    private bool isDeleted;

    [ObservableProperty]
    private ObservableCollection<ValidationItemViewModel> validations = [];

    public Func<string, Task>? NotifyPropertyChange { get; set; }

    private string? _comparisonFingerprint;
    private List<PropertyInfo> _entityProperties = [];
    private readonly List<PropertyInfo> _dtoProperties = [];
    private readonly List<string> _propertyNames = [];
    protected readonly List<ISendMessage> _updateSubscribers = [];

    protected TEntity? _originalEntity;

    protected DtoBase(List<ISendMessage> updateSubscribers)
    {
        _updateSubscribers = updateSubscribers;
        PopulatePropertiesInfo();
        _comparisonFingerprint = GetCurrentFingerprint();
    }

    protected virtual Task<bool> CanBeDeleted() => Task.FromResult(true);

    public List<ISendMessage> GetUpdateSubscribers() => _updateSubscribers;

    public async Task InitializeFromEntity(TEntity entity, bool isNew)
    {
        PopulatePropertiesInfo();
        await LoadEntity(entity, isNew);
        _comparisonFingerprint = GetCurrentFingerprint();
    }

    public async Task SetOriginalEntity()
    {
        _originalEntity = ToEntity();
        SetCurrentFingerprint();
        await ProcessCheckForModelChanges();
    }

    public async Task DeleteItem()
    {
        IsDeleted = true;
    }

    public async Task UndeleteItem()
    {
        IsDeleted = false;
    }

    public async Task RollBackChaneges()
    {
        if (_originalEntity is null)
            throw new InvalidOperationException("Original entity is not set. Cannot roll back changes.");

        await LoadEntity(_originalEntity, IsNew);
    }

    protected virtual Task<List<ValidationItemViewModel>> ImplementValidate() =>
        Task.FromResult(new List<ValidationItemViewModel>());

    protected async override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);

        if (NotifyPropertyChange is not null && !string.IsNullOrEmpty(e.PropertyName))
        {
            await NotifyPropertyChange(e.PropertyName);
        }

        if (!string.IsNullOrEmpty(e.PropertyName) && _propertyNames.Contains(e.PropertyName))
        {
            await ProcessCheckForModelChanges();
            foreach (var subscriber in _updateSubscribers)
            {
                await subscriber.SendMessage(this, MessageConstants.PROPERTY_CHANGED, e.PropertyName);
            }
        }
    }

    protected virtual async Task ProcessCheckForModelChanges()
    {
        HasChanges = IsNew || GetCurrentFingerprint() != _comparisonFingerprint;
        await ProcessValidationUpdates();
        IsDeleteEnabled = await CanBeDeleted();
        IsSaveEnabled = HasChanges && !HasErrors;
    }

    private async Task ProcessValidationUpdates()
    {
        var errors = await ImplementValidate();
        Validations.Clear();
        foreach (var error in errors)
        {
            Validations.Add(error);
        }

        OnPropertyChanged(nameof(Validations));
        HasErrors = Validations.Count > 0;
    }

    public void SetCurrentFingerprint() => _comparisonFingerprint = GetCurrentFingerprint();

    private void PopulatePropertiesInfo()
    {
        _entityProperties = [.. typeof(TEntity).GetProperties().Where(p => p.CanRead && p.CanWrite)];

        foreach (var property in _entityProperties)
        {
            var dtoProperty = typeof(TDto).GetProperty(property.Name);
            if (dtoProperty is not null && dtoProperty.CanRead && dtoProperty.CanWrite)
            {
                _dtoProperties.Add(dtoProperty);
            }

            _propertyNames.Add(property.Name);
        }
    }

    private string GetCurrentFingerprint()
    {
        var sb = new StringBuilder();
        foreach (var property in _dtoProperties)
        {
            var value = property.GetValue(this);
            sb.Append($"{property.Name}:{value?.ToString() ?? "null"};");
        }

        return sb.ToString();
    }

    public TEntity ToEntity()
    {
        var entity = Activator.CreateInstance<TEntity>();

        foreach (var property in _entityProperties)
        {
            var dtoProperty = _dtoProperties.FirstOrDefault(p => p.Name == property.Name);
            if (dtoProperty is not null)
            {
                var value = dtoProperty.GetValue(this);
                property.SetValue(entity, value);
            }
        }

        return entity;
    }

    public async Task LoadEntity(TEntity entity, bool isNew)
    {
        if (entity is null)
            throw new ArgumentNullException(nameof(entity), "Entity cannot be null.");

        foreach (var property in _entityProperties)
        {
            var dtoProperty = _dtoProperties.FirstOrDefault(p => p.Name == property.Name);
            if (dtoProperty is not null)
            {
                var value = property.GetValue(entity);
                dtoProperty.SetValue(this, value);
            }
        }

        IsNew = isNew;
        SetCurrentFingerprint();
        await ProcessCheckForModelChanges();
        _originalEntity = entity;
    }
}
