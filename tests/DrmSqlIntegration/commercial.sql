DECLARE @plan uniqueidentifier=NEWID(), @now datetimeoffset=SYSDATETIMEOFFSET();
INSERT dbo.ServicePlan VALUES(@plan,N'fixture',N'EUR',10,1000,1,1,1);
INSERT dbo.RegionalPlanPrice VALUES(NEWID(),@plan,'DE','EUR',10.25,@now,NULL);
INSERT dbo.RegionalPlanPrice VALUES(NEWID(),@plan,'JP','JPY',1200,@now,NULL);
BEGIN TRY
 INSERT dbo.RegionalPlanPrice VALUES(NEWID(),@plan,'DE','EUR',20,@now,NULL);
 THROW 51000,'Duplicate regional price accepted',1;
END TRY
BEGIN CATCH
 IF ERROR_NUMBER() NOT IN (2601,2627) THROW;
END CATCH;
PRINT 'Regional price fixtures passed';
