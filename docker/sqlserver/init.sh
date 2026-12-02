#!/bin/bash

if [ -x /opt/mssql-tools18/bin/sqlcmd ]; then
  SQLCMD=(/opt/mssql-tools18/bin/sqlcmd -C)
else
  SQLCMD=(/opt/mssql-tools/bin/sqlcmd)
fi

/opt/mssql/bin/sqlservr &
pid=$!
trap 'kill $pid 2>/dev/null' TERM INT
trap 'kill $pid 2>/dev/null' EXIT

for i in {1..120}; do
  if "${SQLCMD[@]}" -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -d master -Q "SELECT 1" &>/dev/null; then
    break
  fi
  sleep 1
done

for db in "$@"; do
  "${SQLCMD[@]}" -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -d master -Q "
IF DB_ID(N'$db') IS NULL
    CREATE DATABASE [$db];
" &>/dev/null || true

  "${SQLCMD[@]}" -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -d master -Q "
USE [$db];
IF OBJECT_ID(N'dbo.Products', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Products (
        Id INT NOT NULL IDENTITY(1,1) CONSTRAINT PK_Products PRIMARY KEY,
        Name NVARCHAR(100) NOT NULL,
        Price DECIMAL(10,2) NOT NULL,
        Stock INT NOT NULL
    );
    INSERT INTO dbo.Products (Name, Price, Stock) VALUES
        (N'Product A', 19.99, 120),
        (N'Product B', 29.99, 80),
        (N'Product C', 9.99, 250);
END
IF OBJECT_ID(N'dbo.ServerInfo', N'U') IS NULL
    CREATE TABLE dbo.ServerInfo (ServerName nvarchar(128) NOT NULL, DatabaseName nvarchar(128) NOT NULL);
DELETE FROM dbo.ServerInfo;
INSERT INTO dbo.ServerInfo (ServerName, DatabaseName) VALUES (HOST_NAME(), N'$db');
" &>/dev/null || true
done

wait $pid
