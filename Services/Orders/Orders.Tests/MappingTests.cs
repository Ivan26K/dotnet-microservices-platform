using AutoMapper;
using Microsoft.Extensions.Logging.Abstractions;
using Orders.Bll.Mapping;

namespace Orders.Tests;

public class MappingTests
{
    [Fact]
    public void AutoMapper_configuration_is_valid()
    {
        var config = new MapperConfiguration(c => c.AddProfile<OrdersProfile>(), NullLoggerFactory.Instance);
        config.AssertConfigurationIsValid();
    }
}
