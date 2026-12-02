-- Run once by the clickhouse-server image (/docker-entrypoint-initdb.d) on an empty data volume.
-- Same shape as the SQL Server dev databases: Products (3 rows) and ServerInfo (host + database).

CREATE DATABASE IF NOT EXISTS DbAnalytics_One;
CREATE DATABASE IF NOT EXISTS DbAnalytics_Two;

CREATE TABLE IF NOT EXISTS DbAnalytics_One.Products
(
    Id UInt32,
    Name String,
    Price Decimal(10, 2),
    Stock Int32
)
ENGINE = MergeTree
ORDER BY Id;

CREATE TABLE IF NOT EXISTS DbAnalytics_Two.Products AS DbAnalytics_One.Products;

INSERT INTO DbAnalytics_One.Products VALUES (1, 'Product A', 19.99, 120), (2, 'Product B', 29.99, 80), (3, 'Product C', 9.99, 250);
INSERT INTO DbAnalytics_Two.Products VALUES (1, 'Product A', 19.99, 120), (2, 'Product B', 29.99, 80), (3, 'Product C', 9.99, 250);

CREATE TABLE IF NOT EXISTS DbAnalytics_One.ServerInfo (ServerName String, DatabaseName String) ENGINE = MergeTree ORDER BY tuple();
CREATE TABLE IF NOT EXISTS DbAnalytics_Two.ServerInfo AS DbAnalytics_One.ServerInfo;

INSERT INTO DbAnalytics_One.ServerInfo SELECT hostName(), 'DbAnalytics_One';
INSERT INTO DbAnalytics_Two.ServerInfo SELECT hostName(), 'DbAnalytics_Two';
