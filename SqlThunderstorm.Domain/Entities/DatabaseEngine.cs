namespace SqlThunderstorm.Domain.Entities
{
    /// <summary>
    /// Database engine (DBMS) of a server. Each value needs an <see cref="Services.ISqlEngine"/>
    /// implementation registered in the composition root.
    /// </summary>
    public enum DatabaseEngine
    {
        SqlServer,
        ClickHouse,
        PostgreSql,
        MySql,
        Oracle
    }
}
