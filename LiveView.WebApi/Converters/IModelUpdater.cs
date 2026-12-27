namespace LiveView.WebApi.Converters
{
    /// <summary>
    /// A converter whose DTO cannot simply be copied onto the model from the database, because the fields have other names or types,
    /// or because the DTO holds credentials: they are never sent to the clients, so a missing one means that it does not change.
    /// </summary>
    public interface IModelUpdater<TModel, TDto>
    {
        void UpdateModel(TDto dto, TModel model);
    }
}
