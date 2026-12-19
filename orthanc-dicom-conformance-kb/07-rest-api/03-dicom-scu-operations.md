# REST API of Orthanc — DICOM SCU operations and query/retrieve over REST

> **Source:** <https://orthanc.uclouvain.be/book/users/rest.html>  
> **Retrieved:** 2026-12-19 15:10 (Africa/Addis_Ababa, UTC+03:00)  
> **Content:** reproduced from the official Orthanc documentation; wording is not paraphrased.  
> **Note:** Part of the chapter "REST API of Orthanc". Section order and wording are unchanged.

## REST API chapters in this folder

| File | Content |
| --- | --- |
| [`01-overview-and-resources.md`](01-overview-and-resources.md) | Introduction, Windows cURL warning, upload, browsing and downloading resources |
| [`02-find-changes-deletion.md`](02-find-changes-deletion.md) | `/tools/find`, `/changes`, `/exports`, deletion |
| [`03-dicom-scu-operations.md`](03-dicom-scu-operations.md) | Orthanc peering over HTTP/HTTPS, C-Store, C-Echo, C-Move, C-Get, DIMSE status, C-Find query/retrieve |
| [`04-anonymization-and-modification.md`](04-anonymization-and-modification.md) | Anonymization and modification, further reading |
| [`rest-api-cheatsheet.md`](rest-api-cheatsheet.md) | The official cheat sheet of the REST API |
| [`advanced-rest-api.md`](advanced-rest-api.md) | Jobs, DICOM-ization, PDF/JPEG encapsulation, private tags, Prometheus |

## Sending resources to remote Orthanc over HTTP/HTTPS (through Orthanc peering)

Orthanc can send its DICOM instances to remote Orthanc servers over
HTTP/HTTPS. Such servers are referred to as [Orthanc peers](https://orthanc.uclouvain.be/book/faq/features.html#peers). This process can be triggered by the REST API, which is
described in this section.

### Configuration

You first have to declare the Url of the remote orthanc inside the
[configuration file](https://orthanc.uclouvain.be/book/users/configuration.html#configuration). For instance, here is how
to declare a remote orthanc peer:

```
...
"OrthancPeers" : {
  "sample" : [ "http://localhost:8043" ], // short version
  "sample2" : {                           // long version
    "Url" : "http://localhost:8044",
    "Username" : "alice",                          // optional
    "Password" : "alicePassword",                  // optional
    "HttpHeaders" : { "Token" : "Hello world" },   // optional
    "CertificateFile" : "client.crt",              // optional (only if using client certificate authentication)
    "CertificateKeyFile" : "client.key",           // optional (only if using client certificate authentication)
    "CertificateKeyPassword" : "certpass"          // optional (only if using client certificate authentication)
},
...
```

Such a configuration would enable Orthanc to connect to two other
Orthanc instances that listens on the localhost on the ports 8043
and 8044. The peers that are known to Orthanc can be queried:

```
$ curl http://localhost:8042/peers?expand
```

Instead of using the configuration file, peers can be created or
updated through the REST API using the `PUT` method of HTTP:

```
$ curl -v -X PUT http://localhost:8042/peers/sample -d '{"Url" : "http://127.0.0.1:8043"}'
```

One peer can also be removed using the `DELETE` method as follows:

```
$ curl -v -X DELETE http://localhost:8042/peers/sample
```

Note that, by default, peers are read from the Orthanc configuration
files and are updated in Orthanc memory only. If you want your
modifications to be persistent, you should configure Orthanc to store
its peers in the database. This is done through this configuration:

```
...
"OrthancPeersInDatabase" : true,
...
```

### Sending One Resource

Once you have identified the Orthanc identifier of the DICOM resource
that would like to send [as explained above](https://orthanc.uclouvain.be/book/users/rest.html#rest-access), you
would use the following command to send it:

```
$ curl -X POST http://localhost:8042/peers/sample/store -d c4ec7f68-9b162055-2c8c5888-5bf5752f-155ab19f
```

The `/sample/` component of the URI corresponds to the identifier of
the remote modality, as specified above in the configuration file.

Note that you can send isolated DICOM instances with this command, but
also entire patients, studies or series. It is possible to send multiple instances with a single POST
request:

```
$ curl -X POST http://localhost:8042/peers/sample/store -d '["d4b46c8e-74b16992-b0f5ca11-f04a60fa-8eb13a88","d5604121-7d613ce6-c315a5-a77b3cf3-9c253b23","cb855110-5f4da420-ec9dc9cb-2af6a9bb-dcbd180e"]'
```

Note that the list of resources to be sent can include the
[Orthanc identifiers](https://orthanc.uclouvain.be/book/faq/orthanc-ids.html#orthanc-ids) of entire patients,
studies or series as well.

**Important remark:** Neither the [metadata](https://orthanc.uclouvain.be/book/faq/features.html#metadata), nor the
[attachments](https://orthanc.uclouvain.be/book/faq/features.html#attachments) are transferred between the Orthanc
peers. This is because metadata and attachments are considered as
local to one Orthanc server.

### Testing connectivity with a remote peer

In version 1.5.9+, we have introduced a route to retrieve the `/system` info from
a remote peer. This route can also be used to test the connectivity with that peer
without actually sending a DICOM resource.:

```
$ curl http://localhost:8042/peers/sample/system
```

### Using HTTPS

If you’re transfering medical data over internet, it is mandatory to
use HTTPS.

On the server side, we recommend to put Orthanc behind an [HTTPS
server that will take care of the TLS](https://orthanc.uclouvain.be/book/faq/https.html#https).

On the client side, in order for the client Orthanc to recognize the
server certificate, you’ll have to provide a path to the CA
(certification authority) certificates. This is done in the
configuration file through this configurationg:

```
...
"HttpsCACertificates" : "/etc/ssl/certs/ca-certificates.crt,
...
```

If you want your server to accept incoming connections for known hosts only, you can either:

- configure a firewall to accept incoming connections from known IP addresses
- configure your client Orthanc to use a client certificate to authenticate at the Server. This is done through the `CertificateFile`, `CertificateKeyFile` and `CertificateKeyPassword` entries in the configuration file.

## Sending resources to remote modalities (through DICOM C-Store)

Orthanc can send its DICOM instances to remote DICOM modalities (C-Store SCU). This process
can be triggered by the REST API.

### Configuration

You first have to declare the AET, the IP address and the port number
of the remote modality inside the [configuration file](https://orthanc.uclouvain.be/book/users/configuration.html#configuration). For instance, here is how to declare a remote
modality:

```
...
"DicomModalities" : {
  "sample" : [ "ORTHANCA", "127.0.0.1", 2000 ], // short version
  "sample2" : {                                 // long version
    "AET" : "ORTHANCB",
    "Port" : 2001,
    "Host" : "127.0.0.1",
    "Manufacturer" : "Generic",
    "AllowEcho" : true,
    "AllowFind" : true,
    "AllowMove" : true,
    "AllowStore" : true
  }
},
...
```

Such a configuration would enable Orthanc to connect to two DICOM
stores (for instance, other Orthanc instances) that listens on the
localhost on the port 2000 & 2001. The modalities that are known to Orthanc
can be queried:

```
$ curl http://localhost:8042/modalities?expand
```

Instead of using the configuration file, modalities can be created or
updated through the REST API using the `PUT` method of HTTP:

```
$ curl -v -X PUT http://localhost:8042/modalities/sample -d '{"AET" : "ORTHANCC", "Host": "127.0.0.1", "Port": 2002}'
```

One modality can also be removed using the `DELETE` method as follows:

```
$ curl -v -X DELETE http://localhost:8042/modalities/sample
```

Note that, by default, modalities are read from the Orthanc
configuration files and are updated in Orthanc memory only. If you
want your modifications to be persistent, you should configure Orthanc
to store the modalities in the database. This is done through this
configuration:

```
...
"DicomModalitiesInDatabase" : true,
...
```

### Sending One Resource

Once you have identified the Orthanc identifier of the DICOM resource
that would like to send [as explained above](https://orthanc.uclouvain.be/book/users/rest.html#rest-access), you
would use the following command to send it:

```
$ curl -X POST http://localhost:8042/modalities/sample/store -d c4ec7f68-9b162055-2c8c5888-5bf5752f-155ab19f
```

The `/sample/` component of the URI corresponds to the identifier of
the remote modality, as specified above in the configuration file.

Note that you can send isolated DICOM instances with this command, but
also entire patients, studies or series.

Various optional fields are also available. i.e, if you need to
monitor the state of a transfer, you can start the transfer in [asynchronous mode](https://orthanc.uclouvain.be/book/users/advanced-rest.html#jobs), which will provide you with the identifier of the Orthanc job:

```
$ curl -X POST http://localhost:8042/modalities/sample/store \
  --data '{
            "Resources" : ["d4b46c8e-74b16992-b0f5ca11-f04a60fa-8eb13a88"],
            "Synchronous" : false,
            "LocalAet" : "ORTHANC",
            "MoveOriginatorAet": "ORTHANC",
            "MoveOriginatorID": 1234,
            "Timeout": 10,
            "StorageCommitment": false
          }'
```

### Bulk Store SCU

Each time a POST request is made to `/modalities/.../store`, a new
DICOM association is possibly established. This may lead to a large
communication overhead if sending multiple isolated instances by
making one REST call for each of these instances.

To circumvent this problem, you have 2 possibilities:

1. Set the `DicomAssociationCloseDelay` option in the
   [configuration file](https://orthanc.uclouvain.be/book/users/configuration.html#configuration) to a non-zero value. This
   will keep the DICOM connection open for a certain amount of time,
   waiting for new instances to be routed. This is useful if
   autorouting images [using Lua](https://orthanc.uclouvain.be/book/users/lua.html#lua-auto-routing).
2. It is possible to send multiple instances with a single POST
   request (so-called “Bulk Store SCU”, available from Orthanc
   0.5.2):

   ```
$ curl -X POST http://localhost:8042/modalities/sample/store -d '["d4b46c8e-74b16992-b0f5ca11-f04a60fa-8eb13a88","d5604121-7d613ce6-c315a5-a77b3cf3-9c253b23","cb855110-5f4da420-ec9dc9cb-2af6a9bb-dcbd180e"]'
```

   The list of the resources to be sent are given as a JSON array. In
   this case, a single DICOM connection is used. [Sample code is
   available](https://orthanc.uclouvain.be/hg/orthanc/file/default/OrthancServer/Resources/Samples/Python/HighPerformanceAutoRouting.py).

   Note that the list of resources to be sent can include the
   [Orthanc identifiers](https://orthanc.uclouvain.be/book/faq/orthanc-ids.html#orthanc-ids) of entire patients,
   studies or series as well.

## Performing C-Echo

To validate the DICOM connectivity between Orthanc and a remote modality,
you can perform a C-ECHO:

```
$ curl -X POST http://localhost:8042/modalities/sample/echo -d '{}'
```

From Orthanc 1.7.0, you can include an extra `Timeout` field:

```
$ curl -X POST http://localhost:8042/modalities/sample/echo -d '{ "Timeout": 10 }'
```

If no `Timeout` parameter is specified, the value of the `DicomScuTimeout`
configuration is used as a default. If `Timeout` is set to zero, this means
no timeout.

NB: A body containing a valid JSON object is needed by
`/modalities/{id}/echo` since Orthanc 1.7.0.

## Performing C-Move

You can perform a DICOM C-Move to move a specific study from one modality
to another (including Orthanc itself if you don’t specify the `TargetAet`
field).

I.e. to move a study whose you know the `StudyInstanceUID` from
the modality `sample` to another Orthanc whose AET is `ORTHANCB`:

```
$ curl --request POST --url http://localhost:8042/modalities/samples/move \
  --data '{
            "Level" : "Study",
            "Resources" : [
              {
                "StudyInstanceUID": "1.2.840.113543.6.6.4.7.64067529866380271256212683512383713111129"
              }
            ],
            "TargetAet": "ORTHANCB",
            "Timeout": 60
          }'
```

## Performing C-Get (new in Orthanc 1.12.6)

You can perform a DICOM C-Get to retrieve a specific study from one modality.

I.e. to move a study whose you know the `StudyInstanceUID` from
the modality `sample` to this Orthanc instance:

```
$ curl --request POST --url http://localhost:8042/modalities/samples/get \
  --data '{
            "Level" : "Study",
            "Resources" : [
              {
                "StudyInstanceUID": "1.2.840.113543.6.6.4.7.64067529866380271256212683512383713111129"
              }
            ],
            "Timeout": 60
          }'
```

**Note:** When initiating the DICOM association to perform a C-Get, Orthanc
needs to propose the SOP classes that it will accept to receive. By default,
Orthanc will propose the 120 most common SOP classes defined in the DCMTK library.
If you know the resources you are going to retrieve contain uncommon SOP classes,
you may provide a `"SOPClassesInStudy"` field in the payload. In this case, Orthanc
will only propose these SOP classes during the association; provided that they are
accepted by Orthanc (see `"AcceptedSopClasses"/"RejectedSopClasses"` configurations):

```
$ curl --request POST --url http://localhost:8042/modalities/samples/get \
  --data '{
            "Level" : "Study",
            "Resources" : [
              {
                "StudyInstanceUID": "1.2.840.113543.6.6.4.7.64067529866380271256212683512383713111129",
                "SOPClassesInStudy": "1.2.840.10008.5.1.4.34.10\\1.2.840.10008.5.1.4.34.7"
              }
            ],
            "Timeout": 60
          }'
```

## DIMSE Error status (new in Orthanc 1.12.10)

Starting with Orthanc 1.12.10, when performing C-Move, C-Get and C-Store
operations, you can get access to the `DIMSE Error Status` and, possibly,
to the instances ids that have been received during the C-Move or C-Get retrieve
operations.

For example, for a permissive `C-Move` or `C-Get` operation to retrieve 3 studies from a remote
modality:

```
$ curl -v http://localhost:8042/modalities/sample/move \
  --data '{
            "Permissive": true,
            "Level" : "Study",
            "TargetAet": "ORTHANC",
            "Resources" : [
              {"StudyInstanceUID" : "1.2.3"},
              {"StudyInstanceUID" : "3.4.5"}
            ]
          }
```

You’ll get this type of response:

```
{
 "Description" : "REST API",
 "Details" :
 [
    {
       "DimseErrorStatus" : 0,
       "Query" : {
          "0008,0052" : "STUDY",
          "0020,000d" : "1.2.3"
       },
       "ReceivedInstancesIds" :
          ["ca58b590-8a115ed5-906f7f21-c7af8058-2637f722"]
    },
    {
       "DimseErrorStatus" : 49152,
       "Query" : {
          "0008,0052" : "STUDY",
          "0020,000d" : "3.4.5"
       },
       "ReceivedInstancesIds" : []
    }
 ],
 "LocalAet" : "ORTHANC",
 "Query" :
 [
    {
       "0008,0052" : "STUDY",
       "0020,000d" : "1.2.3"
    },
    {
       "0008,0052" : "STUDY",
       "0020,000d" : "3.4.5"
    }
 ],
 "RemoteAet" : "SAMPLE",
 "TargetAet" : "ORTHANC"
```

If you are creating an asynchronous operation, you’ll get the same detailed
information in the `Content.Details` field of the job.

If you are running a non-permissive operation (default), for example, a `C-Get`:

```
$ curl -v http://localhost:8042/modalities/sample/get \
  --data '{
            "Permissive": false,
            "Level" : "Study",
            "Resources" : [
              {"StudyInstanceUID" : "1.2.3"},
              {"StudyInstanceUID" : "3.4.5"}
            ]
          }
```

If one of the resource is missing, you’ll get a `RetrieveJob` error payload
in the HTTP response:

```
{
  "Details" : "C-GET SCU to AET \"SAMPLE\" has failed with DIMSE status 0xC000",
  "ErrorPayload" :
  {
    "Content" :
    [
      {
        "DimseErrorStatus" : 0,
        "Query" : {
          "0008,0052" : "STUDY",
          "0020,000d" : "1.2.3"
        },
        "ReceivedInstancesIds" :
          ["ca58b590-8a115ed5-906f7f21-c7af8058-2637f722"]
      },
      {
        "DimseErrorStatus" : 49152,
        "Query" : {
          "0008,0052" : "STUDY",
          "0020,000d" : "3.4.5"
        },
        "ReceivedInstancesIds" : []
      }
    ],
    "Type" : "RetrieveJob"
  },
  "HttpError" : "Internal Server Error",
  "HttpStatus" : 500,
  "Message" : "Error in the network protocol",
  "Method" : "POST",
  "OrthancError" : "Error in the network protocol",
  "OrthancStatus" : 9,
  "Uri" : "/modalities/sample/get"
}
```

If you are running a non-permissive `C-Store` operation that fails, for example:

```
$ curl -v http://localhost:8042/modalities/sample/store \
  --data '{
            "Resources" : ["595df1a1-74fe920a-4b9e3509-826f17a3-762a2dc3"]
          }
```

You’ll get a simple `Dimse` error payload like:

```
{
  "Details" : "C-STORE SCU to AET \"SAMPLE\" has failed with DIMSE status 0xA700",
  "ErrorPayload" :
  {
    "Content" :
    {
      "DimseErrorStatus" : 42752
    },
    "Type" : "Dimse"
  },
  "HttpError" : "Internal Server Error",
  "HttpStatus" : 500,
  "Message" : "Error in the network protocol",
  "Method" : "POST",
  "OrthancError" : "Error in the network protocol",
  "OrthancStatus" : 9,
  "Uri" : "/modalities/sample/store"
}
```

## Performing Query/Retrieve (C-Find)

*Section contributed by Bryan Dearlove*

Orthanc can be used to perform queries on the local Orthanc instance,
or on remote modalities through the REST API.

To perform a query of a remote modality you must define the modality
within the [configuration file](https://orthanc.uclouvain.be/book/users/configuration.html#configuration) (See
Configuration section under Sending resources to remote modalities).

### Performing Queries on Modalities

To initiate a query you perform a POST command against the Modality
with the identifiers you are looking for. The the example below we are
performing a study level query against the modality sample for any
study descriptions with the word chest within it. This search is case
insensitive unless configured otherwise within the Orthanc
configuration file:

```
$ curl --request POST \
  --url http://localhost:8042/modalities/sample/query \
  --data '{
            "Level" : "Study",
            "Query" : {
              "PatientID" : "",
              "StudyDescription" : "*Chest*",
              "PatientName" : ""
            }
          }'
```

You might be interested in including the `Normalize` option to bypass
the normalization of the outgoing C-FIND queries. For instance, for
the `InstitutionName` to be included at the `Study` level, one would
run:

```
$ curl -v http://localhost:8042/modalities/sample/query -X POST -d \
  '{"Level":"Study","Query":{"InstitutionName":"a"},"Normalize":false}'
```

You will receive back an ID which can be used to retrieve more
information with GET commands or C-Move requests with a POST Command:

```
{
   "ID": "5af318ac-78fb-47ff-b0b0-0df18b0588e0",
   "Path": "/queries/5af318ac-78fb-47ff-b0b0-0df18b0588e0"
}
```

### Additional Options

You can use patient identifiers by including the `*` within your
search. For example if you were searching for a name beginning with
`Jones` you can do:

```
"PatientName":"Jones*"
```

If you wanted to search for a name with the words `Jo` anywhere
within it you can do:

```
"PatientName":"*Jo*"
```

To perform date searches you can specify within StudyDate a starting
date and/or a before date. For example `"StudyDate":"20180323-"`
would search for all study dates after the specified date to
now. Doing `"StudyDate":"20180323-20180325"` would search for all
study dates between the specified date.

### Reviewing Level

```
$ curl --request GET --url http://localhost:8042/queries/5af318ac-78fb-47ff-b0b0-0df18b0588e0/level
```

Will retrieve the level with which the query was performed, Study,
Series or Instance.

### Reviewing Modality

```
$ curl --request GET --url http://localhost:8042/queries/5af318ac-78fb-47ff-b0b0-0df18b0588e0/modality
```

Will provide the modality name which the original query was performed against.

### Reviewing Query

To retrieve information on what identifiers the query was originally
performed using you can use the query filter:

```
$ curl --request GET --url http://localhost:8042/queries/5af318ac-78fb-47ff-b0b0-0df18b0588e0/query
```

### Reviewing Query Answers

You are able to individually review each answer returned by performing
a GET with the answers parameter:

```
$ curl --request GET --url http://localhost:8042/queries/5af318ac-78fb-47ff-b0b0-0df18b0588e0/answers
```

You will get a JSON back with numbered identifiers for each answer you
received back. For example because we performed a Study level query we
received back 5 studies answers back. We are able to query each answer
for content details:

```
$ curl --request GET --url http://localhost:8042/queries/5af318ac-78fb-47ff-b0b0-0df18b0588e0/answers/0/content
```

If there are content items missing, you may add them by adding that
identifier to the original query. For example if we wanted Modalities
listed in this JSON answer in the initial query we would add to the
POST body: `"ModalitiesInStudy":""`

### Performing Retrieve

Starting from Orthanc 1.12.6, you may retrieve resources following
a C-Find either through C-Move (unique and default method until Orthanc 1.12.5)
or through C-Get (available since Orthanc 1.12.6).

The default retrieve method is defined by the `"DicomDefaultRetrieveMethod"` configuration
whose default value is `"C-MOVE"` to keep backward compatibility with prior
Orthanc versions.

The retrieve method can also be overriden at each modality level in the `"RetrieveMethod"`
field of each `"DicomModalities"` entry.

Furthermore, when calling the `/queries/../retrieve` REST API endpoint, you may specify
the `"RetrieveMethod"` in the payload to force the retrieve method for this specific call.

### Performing Retrieve (with C-Move)

If `C-MOVE` is the default retrieve method, you can perform a C-Move to retrieve all studies within the original
query using a post command by identifying the target modality AET (named in this
example `ORTHANC`) directly in the POST payload:

```
$ curl --request POST --url http://localhost:8042/queries/5af318ac-78fb-47ff-b0b0-0df18b0588e0/retrieve --data ORTHANC
```

You are also able to perform individual C-Moves for a content item by
specifying that individual content item:

```
$ curl --request POST --url http://localhost:8042/queries/5af318ac-78fb-47ff-b0b0-0df18b0588e0/answers/0/retrieve --data ORTHANC
```

If a C-Move takes too long (for example, performing a C-Move of a big
study), you may run the request in [asynchronous mode](https://orthanc.uclouvain.be/book/users/advanced-rest.html#jobs),
which will create a job in Orthanc:

```
$ curl --request POST --url http://localhost:8042/queries/5af318ac-78fb-47ff-b0b0-0df18b0588e0/retrieve \
  --data '{ "TargetAet": "ORTHANC", \
            "RetrieveMethod": "C-MOVE", \
            "Synchronous": false \
          }'
```

The answer of this POST request is the job ID taking care of the
C-Move command, [whose status can be monitored](https://orthanc.uclouvain.be/book/users/advanced-rest.html#jobs-monitoring)
in order to detect failure or completion:

```
{
    "ID" : "11541b16-e368-41cf-a8e9-3acf4061d238",
    "Path" : "/jobs/11541b16-e368-41cf-a8e9-3acf4061d238"
}
```

### Performing Retrieve (with C-Get)

If `C-GET` is the default retrieve method, you can perform a C-Get to retrieve all studies within the original
query using a POST command with an empty payload:

```
$ curl --request POST --url http://localhost:8042/queries/5af318ac-78fb-47ff-b0b0-0df18b0588e0/retrieve --data """
```

You are also able to perform individual C-Gets for a content item by
specifying that individual content item:

```
$ curl --request POST --url http://localhost:8042/queries/5af318ac-78fb-47ff-b0b0-0df18b0588e0/answers/0/retrieve --data ""
```

If a C-Get takes too long (for example, performing a C-Get of a big
study), you may run the request in [asynchronous mode](https://orthanc.uclouvain.be/book/users/advanced-rest.html#jobs),
which will create a job in Orthanc:

```
$ curl --request POST --url http://localhost:8042/queries/5af318ac-78fb-47ff-b0b0-0df18b0588e0/retrieve \
  --data '{ "RetrieveMethod": "C-GET", \
            "Synchronous": false \
          }'
```

The answer of this POST request is the job ID taking care of the
C-GET command, [whose status can be monitored](https://orthanc.uclouvain.be/book/users/advanced-rest.html#jobs-monitoring)
in order to detect failure or completion:

```
{
    "ID" : "11541b16-e368-41cf-a8e9-3acf4061d238",
    "Path" : "/jobs/11541b16-e368-41cf-a8e9-3acf4061d238"
}
```
