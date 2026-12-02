-- Run once by the gvenzl/oracle-free image (/container-entrypoint-initdb.d, as SYS) on the first start.
-- Same shape as the other dev databases: Products (3 rows) and ServerInfo (host + database), here in two
-- schemas of the FREEPDB1 service (SQL Thunderstorm database names FREEPDB1/DBORDERS_ONE and FREEPDB1/DBORDERS_TWO).
-- The sqlthunderstorm user (APP_USER of the image) gets DBA: it is a dev box, and the tests create and drop tables.
-- Unquoted identifiers are upper case in Oracle: result columns come back as ID, NAME, PRICE, STOCK.

ALTER SESSION SET CONTAINER = FREEPDB1;

GRANT DBA TO sqlthunderstorm;

CREATE USER DbOrders_One NO AUTHENTICATION DEFAULT TABLESPACE USERS QUOTA UNLIMITED ON USERS;
CREATE USER DbOrders_Two NO AUTHENTICATION DEFAULT TABLESPACE USERS QUOTA UNLIMITED ON USERS;

CREATE TABLE DbOrders_One.Products (Id NUMBER(10) PRIMARY KEY, Name VARCHAR2(100) NOT NULL, Price NUMBER(10, 2) NOT NULL, Stock NUMBER(10) NOT NULL);
INSERT INTO DbOrders_One.Products VALUES (1, 'Product A', 19.99, 120);
INSERT INTO DbOrders_One.Products VALUES (2, 'Product B', 29.99, 80);
INSERT INTO DbOrders_One.Products VALUES (3, 'Product C', 9.99, 250);
CREATE TABLE DbOrders_One.ServerInfo (ServerName VARCHAR2(100) NOT NULL, DatabaseName VARCHAR2(100) NOT NULL);
INSERT INTO DbOrders_One.ServerInfo VALUES ('oracle-dev', 'DBORDERS_ONE');

CREATE TABLE DbOrders_Two.Products (Id NUMBER(10) PRIMARY KEY, Name VARCHAR2(100) NOT NULL, Price NUMBER(10, 2) NOT NULL, Stock NUMBER(10) NOT NULL);
INSERT INTO DbOrders_Two.Products VALUES (1, 'Product A', 19.99, 120);
INSERT INTO DbOrders_Two.Products VALUES (2, 'Product B', 29.99, 80);
INSERT INTO DbOrders_Two.Products VALUES (3, 'Product C', 9.99, 250);
CREATE TABLE DbOrders_Two.ServerInfo (ServerName VARCHAR2(100) NOT NULL, DatabaseName VARCHAR2(100) NOT NULL);
INSERT INTO DbOrders_Two.ServerInfo VALUES ('oracle-dev', 'DBORDERS_TWO');

COMMIT;
