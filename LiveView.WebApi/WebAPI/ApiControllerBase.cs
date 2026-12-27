using System.Collections.Generic;
using System.Linq;
using LiveView.Web.Services;
using LiveView.WebApi.Converters;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Mtf.Database.Interfaces;
using Mtf.Extensions.Interfaces;
using Mtf.Web.Interfaces;

namespace LiveView.WebApi.WebAPI
{
    [ApiController]
    [Route("api/[controller]")]
    public abstract class ApiControllerBase<TDto, TModel, TIdType, TRepository, TConverter> : ControllerBase
        where TDto : IHaveIdWithSetter<TIdType>
        where TModel : IHaveId<TIdType>
        where TIdType : struct
        where TRepository : IRepository<TModel, TIdType>
        where TConverter : IConverter<TModel, TDto>
    {
        protected ILogger Logger { get; }

        protected TRepository Repository { get; }

        protected TConverter Converter { get; }

        protected ApiControllerBase(ILogger logger, TRepository repository, TConverter converter)
        {
            Logger = logger;
            Repository = repository;
            Converter = converter;
        }

        [HttpGet]
        public virtual ActionResult<IEnumerable<TDto>> GetAll()
        {
            Logger.LogInformation("Getting all {Entity}s", typeof(TModel).Name);
            var value = Repository.SelectAll()?.Where(MaySee).Select(ToDto);
            return Ok(value);
        }

        [HttpGet("{id}")]
        public virtual ActionResult<TDto> GetById(TIdType id)
        {
            Logger.LogInformation("Getting {Entity} with id: {Id}", typeof(TModel).Name, id);
            var model = SelectVisible(id);
            if (model == null)
            {
                return NotFound();
            }
            return Ok(ToDto(model));
        }

        [HttpPost]
        public virtual ActionResult<TDto> Create(TDto dto)
        {
            Logger.LogInformation("Creating a new {Entity}", typeof(TModel).Name);
            var model = Converter.ToModel(dto);
            if (model == null)
            {
                return BadRequest("Invalid data");
            }
            var id = Repository.InsertAndReturnId<TIdType>(model);
            dto.Id = id;
            Logger.LogInformation("{Entity} created with id: {Id}", typeof(TModel).Name, id);
            // As it was stored, without the credentials that were sent.
            var created = Select(id);
            return CreatedAtAction(nameof(GetById), new { id }, created == null ? dto : ToDto(created));
        }

        [HttpPut("{id}")]
        public virtual IActionResult Update(TIdType id, TDto dto)
        {
            Logger.LogInformation("Updating {Entity} with id: {Id}", typeof(TModel).Name, id);
            // The DTO does not have every field of the model: the others must keep their values.
            var model = SelectVisible(id);
            if (model == null)
            {
                return NotFound();
            }
            dto.Id = id;
            if (Converter is IModelUpdater<TModel, TDto> modelUpdater)
            {
                modelUpdater.UpdateModel(dto, model);
            }
            else
            {
                PropertyCopier.CopyMatchingProperties(dto, model);
            }
            Repository.Update(model);
            Logger.LogInformation("{Entity} with id: {Id} updated successfully", typeof(TModel).Name, id);
            return NoContent();
        }

        protected abstract TModel Select(TIdType id);

        /// <summary>Whether the caller may know of the item; an item that must not be seen is answered as a missing one.</summary>
        protected virtual bool MaySee(TModel model) => true;

        /// <summary>What the caller gets of the item.</summary>
        protected virtual TDto ToDto(TModel model) => Converter.ToDto(model);

        private TModel? SelectVisible(TIdType id)
        {
            var model = Select(id);
            return model != null && MaySee(model) ? model : default;
        }

        [HttpDelete("{id}")]
        public virtual IActionResult Delete(TIdType id)
        {
            Logger.LogInformation("Deleting {Entity} with id: {Id}", typeof(TModel).Name, id);
            var model = SelectVisible(id);
            if (model == null)
            {
                return NotFound();
            }
            Repository.Delete(id);
            Logger.LogInformation("{Entity} with id: {Id} deleted successfully", typeof(TModel).Name, id);
            return NoContent();
        }
    }
}
