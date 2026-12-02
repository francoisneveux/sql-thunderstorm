-- Run once by the postgres image (/docker-entrypoint-initdb.d, through psql) on an empty data volume.
-- Same shape as the SQL Server dev databases: Products (3 rows) and ServerInfo (host + database).
-- Unquoted identifiers are folded to lower case by PostgreSQL: SELECT * FROM Products works, columns come back as id, name…

CREATE DATABASE "DbCatalog_One";
CREATE DATABASE "DbCatalog_Two";

\connect "DbCatalog_One"

CREATE TABLE Products (Id integer PRIMARY KEY, Name varchar(100) NOT NULL, Price numeric(10, 2) NOT NULL, Stock integer NOT NULL);
INSERT INTO Products VALUES (1, 'Product A', 19.99, 120), (2, 'Product B', 29.99, 80), (3, 'Product C', 9.99, 250);
CREATE TABLE ServerInfo (ServerName text NOT NULL, DatabaseName text NOT NULL);
INSERT INTO ServerInfo VALUES ('postgresql-dev', current_database());

\connect "DbCatalog_Two"

CREATE TABLE Products (Id integer PRIMARY KEY, Name varchar(100) NOT NULL, Price numeric(10, 2) NOT NULL, Stock integer NOT NULL);
INSERT INTO Products VALUES (1, 'Product A', 19.99, 120), (2, 'Product B', 29.99, 80), (3, 'Product C', 9.99, 250);
CREATE TABLE ServerInfo (ServerName text NOT NULL, DatabaseName text NOT NULL);
INSERT INTO ServerInfo VALUES ('postgresql-dev', current_database());
