-- 0003: reference data. Offices and counties are fictional.

INSERT app.Office (OfficeCode, Name, County) VALUES
    ('NRV', N'North River Service Center',    N'Alder'),
    ('HBR', N'Harbor District Office',        N'Bayview'),
    ('MSA', N'Mesa Valley Office',            N'Cedar'),
    ('PNE', N'Pinecrest Regional Office',     N'Dunmore'),
    ('LKS', N'Lakeside Community Office',     N'Elm'),
    ('SUM', N'Summit County Service Center',  N'Fairhaven');

-- Processing standards: SNAP 30 days and Medicaid 45 days follow the federal standards of
-- promptness; TANF and LIHEAP standards are set by each state (values here are for the demo).
INSERT app.Program (ProgramCode, Name, ProcessingDays) VALUES
    ('SNAP',     N'Food Assistance (SNAP)',                   30),
    ('MEDICAID', N'Health Coverage (Medicaid)',               45),
    ('TANF',     N'Cash Assistance (TANF)',                   45),
    ('LIHEAP',   N'Home Energy Assistance (LIHEAP)',          30);

INSERT app.ApplicationStatus (StatusCode, Name, IsFinal, SortOrder) VALUES
    ('Submitted',        N'Submitted',          0, 1),
    ('InReview',         N'In review',          0, 2),
    ('PendingDocuments', N'Pending documents',  0, 3),
    ('Approved',         N'Approved',           1, 4),
    ('Denied',           N'Denied',             1, 5),
    ('Withdrawn',        N'Withdrawn',          1, 6);

INSERT app.StatusTransition (FromStatus, ToStatus, RequiresNote) VALUES
    ('Submitted',        'InReview',         0),
    ('Submitted',        'Withdrawn',        1),
    ('InReview',         'PendingDocuments', 1),
    ('InReview',         'Approved',         0),
    ('InReview',         'Denied',           1),
    ('InReview',         'Withdrawn',        1),
    ('PendingDocuments', 'InReview',         0),
    ('PendingDocuments', 'Denied',           1),
    ('PendingDocuments', 'Withdrawn',        1),
    ('Denied',           'InReview',         1);   -- reopened on appeal

-- Eight caseworkers per office, names built from two short lists.
WITH firsts AS (SELECT v.n, v.name FROM (VALUES (1,N'Avery'),(2,N'Jordan'),(3,N'Morgan'),(4,N'Riley'),
                                              (5,N'Casey'),(6,N'Taylor'),(7,N'Quinn'),(8,N'Rowan')) v(n, name)),
     lasts  AS (SELECT v.n, v.name FROM (VALUES (1,N'Nguyen'),(2,N'Garcia'),(3,N'Patel'),(4,N'Okafor'),
                                              (5,N'Kim'),(6,N'Silva'),(7,N'Haddad'),(8,N'Novak')) v(n, name))
INSERT app.Caseworker (OfficeId, FullName)
SELECT o.OfficeId, f.name + N' ' + l.name
FROM app.Office AS o
JOIN firsts AS f ON 1 = 1
JOIN lasts  AS l ON l.n = ((f.n + o.OfficeId) % 8) + 1;
