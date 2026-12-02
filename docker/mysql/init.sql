-- Run once by the mysql image (/docker-entrypoint-initdb.d, as root) on an empty data volume.
-- Same shape as the SQL Server dev databases: Products (3 rows) and ServerInfo (host + database).

CREATE DATABASE DbInventory_One;
CREATE DATABASE DbInventory_Two;
GRANT ALL PRIVILEGES ON `DbInventory\_%`.* TO 'sqlthunderstorm'@'%';

USE DbInventory_One;

CREATE TABLE Products (Id int PRIMARY KEY, Name varchar(100) NOT NULL, Price decimal(10, 2) NOT NULL, Stock int NOT NULL);
INSERT INTO Products VALUES (1, 'Product A', 19.99, 120), (2, 'Product B', 29.99, 80), (3, 'Product C', 9.99, 250);
CREATE TABLE ServerInfo (ServerName varchar(100) NOT NULL, DatabaseName varchar(100) NOT NULL);
INSERT INTO ServerInfo VALUES ('mysql-dev', DATABASE());

USE DbInventory_Two;

CREATE TABLE Products (Id int PRIMARY KEY, Name varchar(100) NOT NULL, Price decimal(10, 2) NOT NULL, Stock int NOT NULL);
INSERT INTO Products VALUES (1, 'Product A', 19.99, 120), (2, 'Product B', 29.99, 80), (3, 'Product C', 9.99, 250);
CREATE TABLE ServerInfo (ServerName varchar(100) NOT NULL, DatabaseName varchar(100) NOT NULL);
INSERT INTO ServerInfo VALUES ('mysql-dev', DATABASE());
