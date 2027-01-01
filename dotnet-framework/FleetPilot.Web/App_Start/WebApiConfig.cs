using System.Web.Http;
using FleetPilot.Web.Api;
using Newtonsoft.Json.Serialization;

namespace FleetPilot.Web
{
    public static class WebApiConfig
    {
        public static void Register(HttpConfiguration config)
        {
            config.MessageHandlers.Add(new ReadyHandler());
            config.Filters.Add(new ReadableRequestAttribute());
            config.Filters.Add(new ErrorsAsJsonAttribute());
            config.Formatters.Remove(config.Formatters.XmlFormatter);
            config.Formatters.JsonFormatter.SerializerSettings.ContractResolver = new CamelCasePropertyNamesContractResolver();
            config.MapHttpAttributeRoutes();
        }
    }
}
