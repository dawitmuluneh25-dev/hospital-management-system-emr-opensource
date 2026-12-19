# DICOM networking (protocol, server parameters, services)

> **Source:** <https://orthanc.uclouvain.be/book/dicom-guide.html>  
> **Retrieved:** 2026-12-19 15:10 (Africa/Addis_Ababa, UTC+03:00)  
> **Content:** reproduced from the official Orthanc documentation; wording is not paraphrased.  
> **Note:** Extracted from the chapter "Understanding DICOM with Orthanc", section "DICOM network protocol". Headings are demoted one level; text, code and links are unchanged.

## How to read this file

This is the official narrative description of how Orthanc speaks DICOM on the
network: what a DICOM server parameter is, how Orthanc is configured for it,
and how each DIMSE service is used in practice. The authoritative list of
supported SOP Classes and transfer syntaxes is in
[`02-sop-classes/`](../02-sop-classes/) and
[`04-transfer-syntaxes/`](../04-transfer-syntaxes/); the option-level
configuration reference is in
[`06-configuration/dicom-configuration-reference.md`](../06-configuration/dicom-configuration-reference.md).

## DICOM network protocol

This concludes our overview of the DICOM file format. [As written
above](https://orthanc.uclouvain.be/book/dicom-guide.html#dicom-format), we now describe the second main part of the
DICOM standard, i.e. the **DICOM network protocol**.

### Overview

The DICOM protocol is actually one of the earliest example of [Web
services](https://en.wikipedia.org/wiki/Web_service), long before
the introduction of [SOAP](https://en.wikipedia.org/wiki/SOAP) or
[REST](https://en.wikipedia.org/wiki/Representational_state_transfer). It
allows to:

1. **Test the connection** between two devices ([C-Echo](https://orthanc.uclouvain.be/book/dicom-guide.html#dicom-echo)).
2. **Send images** from the local imaging device to a remote device
   ([C-Store](https://orthanc.uclouvain.be/book/dicom-guide.html#dicom-store)).
3. **Search the content** of a remote device ([C-Find](https://orthanc.uclouvain.be/book/dicom-guide.html#dicom-find)).
4. **Retrieve images** from a remote device ([C-Move](https://orthanc.uclouvain.be/book/dicom-guide.html#dicom-move) or [C-Get](https://orthanc.uclouvain.be/book/dicom-guide.html#dicom-get)).

Here is a picture that summarizes some key concepts:

[![_images/Protocol.svg](https://orthanc.uclouvain.be/book/_images/Protocol.svg)](https://orthanc.uclouvain.be/book/_images/Protocol.svg)

In the DICOM terminology, the client of a DICOM service is called a
**service class user** (SCU), and the server that handles the requests
is called a **service class provider** (SCP). The client sends a
request that is encoded as a DICOM file (the **command**), and the
server answers with a DICOM file.

The connection of a DICOM client to a DICOM server is called an
**association**. Such an association starts with a handshake where the
client and the server agree on which commands can be exchanged between
them, and on which [transfer syntaxes](https://orthanc.uclouvain.be/book/dicom-guide.html#dicom-pixel-data) are
supported. The result of this negotiation is called the **presentation
context**. Once the association is negotiated, this communication
channel can be used to successively send multiple, independent
commands.

### Parameters of a DICOM server

Historically, the DICOM protocol was designed to work over
[point-to-point links](https://en.wikipedia.org/wiki/Point-to-point_(telecommunications)).
Nowadays, the DICOM protocol is used over the [TCP/IP stack](https://en.wikipedia.org/wiki/Internet_protocol_suite). This
implies that a DICOM server can be identified by specifying the
parameters of its [network socket](https://en.wikipedia.org/wiki/Network_socket):

1. Its **IP address** (or, equivalently, its symbolic DNS hostname).
2. Its **TCP port** (the standard DICOM port is 104, but Orthanc uses
   the non-priviliged port 4242 by default).

Furthermore, each imaging device (may it be a client or a server) must
be associated with a symbolic name that is called the **application
entity title (AET)**. The AET is assumed to be unique inside the
Intranet of the hospital. For best compatibility between vendors, the
AET should be only made of alphanumeric characters in upper case (plus
the “`-`” and “`_`” characters), and its length must be below 16
characters.

Taken together, the IP address, the TCP port and the AET describe all
the parameters of a DICOM server. The administrators of a medical
imaging network should carefully keep track of these parameters for
each imaging device, and should define an hospital-wide policy to
assign AETs to new devices.

### Configuring Orthanc

Orthanc can act both as a DICOM client and as a DICOM server,
depending on the parameters in its [configuration file](https://orthanc.uclouvain.be/book/users/configuration.html#configuration). To configure the **DICOM server** of Orthanc, the
following options are especially important:

1. `DicomServerEnabled` must be set to `true`.
2. `DicomAet` must be set to the AET that is reserved to Orthanc.
3. `DicomPort` specifies the TCP port of the DICOM server.

To configure Orthanc as a **DICOM client**, you must list the remote DICOM
servers that are known to Orthanc into the `DicomModalities` option.
For each remote server, you must specify in the following order:

1. An user-friendly, symbolic name for the server that will be
   displayed by [Orthanc Explorer](https://orthanc.uclouvain.be/book/users/cookbook.html#orthanc-explorer) (possibly
   its AET).
2. The AET of the remote server.
3. Its IP address.
4. Its DICOM port (most probably 104, or 4242 if the remote server is
   another instance of Orthanc).

Of course, after any change to the configuration of Orthanc, the
software must be restarted to take the new parameters into account.

**Remark:** The IP address in the `DicomModalities` configuration
option can possibly be replaced by the hostname of the remote modality
(obtained by DNS). This will work if Orthanc acts as an SCU to this
remote modality. However, if the remote modality acts as a SCU that
can contact Orthanc SCP and if the option `DicomCheckModalityHost`
is set to `true`, you are obliged to use an IP address.

### C-Echo: Testing connectivity

Routers might block the DICOM protocol between separate [subnets](https://en.wikipedia.org/wiki/Subnetwork) (often, only the HTTP,
HTTPS and SSH protocols are enabled by default). Furthermore, the
firewalls that are installed on the clients or on the servers might
also block the DICOM protocol. This is especially true for the
[Microsoft Windows firewall](https://en.wikipedia.org/wiki/Windows_Firewall) and for
[RedHat-based GNU/Linux boxes](https://orthanc.uclouvain.be/book/faq/redhat.html#redhat). As a consequence, after
any change in the DICOM topology of an hospital (notably when
connecting two imaging devices), one should always check whether the
DICOM protocol can travel from end to end, i.e. between the DICOM
client and the DICOM server.

This is where the **DICOM Echo service** comes into play. This service
is triggered when the client sends a so-called `C-Echo` command to
the server as its DICOM query. The server answers with an empty DICOM
answer. In practice, to test the connectivity between two devices, you
should:

1. Use the standard command-line tool `ping` to test the **TCP-level
   connectivity** between the client and the server, then
2. Issue the **C-Echo** from the client to the server to test the
   DICOM-level connectivity.

The second step can be done directly from [Orthanc Explorer](https://orthanc.uclouvain.be/book/users/cookbook.html#orthanc-explorer), the embedded administrative interface of Orthanc,
in the “*Query/Retrieve*” panel, as depicted below:

[![_images/Echo.png](https://orthanc.uclouvain.be/book/_images/Echo.png)](https://orthanc.uclouvain.be/book/_images/Echo.png)

In this screenshot, `sample` corresponds to the symbolic name of a
DICOM server that is declared in the `DicomModalities`
[configuration option](https://orthanc.uclouvain.be/book/users/configuration.html#configuration). Once DICOM Echo succeeds,
the client should be able to send images to the server, and to
initiate a query/retrieve. This is the topic of the following
sections.

### C-Store: Sending images to a server

The **DICOM Store Service** is used to send DICOM instances to a
remote imaging device. This service is triggered when the client sends
to the server a so-called `C-Store` command together with the
content of a DICOM instance. Schematically, C-Store works as follows:

[![_images/CStore.svg](https://orthanc.uclouvain.be/book/_images/CStore.svg)](https://orthanc.uclouvain.be/book/_images/CStore.svg)

Orthanc can act both as a C-Store client (SCU) or as a C-Store server
(SCP). In other words, it can either send or receive DICOM files.

In the [Orthanc Explorer](https://orthanc.uclouvain.be/book/users/cookbook.html#orthanc-explorer) interface, each
DICOM resource (patient, study, series or instance) comes with a
button entitled “*Send to remote modality*”. Clicking on this button
allows to send the image to any DICOM server that is declared in the
`DicomModalities` [configuration option](https://orthanc.uclouvain.be/book/users/configuration.html#configuration). In
the following screenshot, all the instances of one patient will be
sent to the device whose symbolic name is `sample`:

[![_images/CStoreGui.png](https://orthanc.uclouvain.be/book/_images/CStoreGui.png)](https://orthanc.uclouvain.be/book/_images/CStoreGui.png)

### C-Find: Browsing the content of a server

The **DICOM Find Service** is used to **search** a list of DICOM
resources that are hosted by some remote DICOM server. The kind of
resource that is looked for (patients, studies or series) must be
specified, leading to the **query level** of the query. Besides the
query level, the query contains a set of filters on DICOM tags of
interest: These filters are essentially [wildcards](https://en.wikipedia.org/wiki/Glob_(programming)) describing the
resources that are looked for. This service is triggered when the
client sends to the server a so-called `C-Find` command that encodes
the query level and the filters. Schematically, C-Find works as
follows:

[![_images/CFind.svg](https://orthanc.uclouvain.be/book/_images/CFind.svg)](https://orthanc.uclouvain.be/book/_images/CFind.svg)

Orthanc can act both as a C-Find client (SCU) or as a C-Find server
(SCP). In other words, it can be used to search the content of a
remote server, and conversely it can inform a remote client about its
own content.

In the [Orthanc Explorer](https://orthanc.uclouvain.be/book/users/cookbook.html#orthanc-explorer) interface, it
is possible to initiate a search at the study level. This feature
is available in the “*Query/Retrieve*” panel, as depicted below:

[![_images/CFindGui1.png](https://orthanc.uclouvain.be/book/_images/CFindGui1.png)](https://orthanc.uclouvain.be/book/_images/CFindGui1.png)

This screenshot shows that we are looking for a study whose associated
patient has a name that starts with “*Brain*”, and that is of MR
modality. Orthanc Explorer then lists the matching studies:

[![_images/CFindGui2.png](https://orthanc.uclouvain.be/book/_images/CFindGui2.png)](https://orthanc.uclouvain.be/book/_images/CFindGui2.png)

It is then possible to click on some matching study, to list the
individual series it is made of:

[![_images/CFindGui3.png](https://orthanc.uclouvain.be/book/_images/CFindGui3.png)](https://orthanc.uclouvain.be/book/_images/CFindGui3.png)

### C-Move: Query/retrieve

This brings us to the last important component of the DICOM network
protocol, the **DICOM Move Service**. This service is notably used to
locally retrieve DICOM files from a remote server, given the results
of a [C-Find query](https://orthanc.uclouvain.be/book/dicom-guide.html#dicom-find). Taken together, `C-Find` and
`C-Move` give rise to the **query/retrieve** mechanism at is at the
core of the exchange of DICOM files within the hospital.

C-Move is probably the part of the DICOM standard that is the less
intuitive, which leads to many configuration problems in medical
imaging networks. This stems from the fact that C-Move is actually not
limited to query/retrieve. It is a more generic protocol that can
involve up to **3 distinct imaging devices**, as depicted below:

[![_images/CMove.svg](https://orthanc.uclouvain.be/book/_images/CMove.svg)](https://orthanc.uclouvain.be/book/_images/CMove.svg)

Whenever an imaging device (called the *issuer* above) initiates a
C-Move command, it asks a DICOM server (called the *source* above) to
send some of its images to another DICOM server (called the *target*
above). Accordingly, a C-Move command encodes the [identifiers](https://orthanc.uclouvain.be/book/dicom-guide.html#dicom-identifiers) of the DICOM resources to be sent, together with
the AET of the target server. To put it in other words, a C-Move
command drives a **C-Store between two remote DICOM servers** (the
*source* and the *target*).

The query/retrieve mechanism corresponds to the special case of a
C-Move command where the target and the issuer are the same imaging
device. The most common configuration problem for query/retrieve is
therefore to forget to declare the AET of the “*issuer/target*” device
into the configuration of the “*source*” device.

Orthanc can act both as a C-Move client (SCU) or as a C-Move server
(SCP). This implies that Orthanc can either initiate a query/retrieve,
or be driven as part of a query/retrieve request. You might want to
give a look at the “[Configuring DICOM Query/Retrieve](https://orthanc.uclouvain.be/book/faq/query-retrieve.html#query-retrieve)” section of this book to
learn how to concretely configure Orthanc for query/retrieve.

A C-Move session can be initiated from the [Orthanc Explorer](https://orthanc.uclouvain.be/book/users/cookbook.html#orthanc-explorer) interface, after a [C-Find query](https://orthanc.uclouvain.be/book/dicom-guide.html#dicom-find) is complete. It is sufficient to click on the download
button that is to the right of the study or series of interest:

[![_images/CMoveGui1.png](https://orthanc.uclouvain.be/book/_images/CMoveGui1.png)](https://orthanc.uclouvain.be/book/_images/CMoveGui1.png)

A dialog box then pops up, asking the AET of the *target* modality.
By default, this field is pre-filled with the AET of Orthanc, which
corresponds to the initiation of a query/retrieve:

[![_images/CMoveGui2.png](https://orthanc.uclouvain.be/book/_images/CMoveGui2.png)](https://orthanc.uclouvain.be/book/_images/CMoveGui2.png)

*Note 1:* Even if C-Move may seem counter-intuitive, this is the most
popular and widespread way to initiate a query/retrieve against a PACS
server. The DICOM standard features an alternative mechanism called
[DICOM C-Get](https://orthanc.uclouvain.be/book/dicom-guide.html#dicom-get) that has been introduced in Orthanc
1.7.0 (see below).

*Note 2:* As [written above](https://orthanc.uclouvain.be/book/dicom-guide.html#dicom-pixel-data), the Orthanc
engine is quite generic and is compatible with many image compression
algorithms (aka. transfer syntax). In particular, during the
[negotiation of a presentation context](https://orthanc.uclouvain.be/book/dicom-guide.html#dicom-protocol-overview), Orthanc reports by default that it is
compatible with the JPEG 2000 encoding. This leads some PACS engines
to compress their images before sending them to Orthanc, so as to
reduce the network bandwidth. Unfortunately, because many medical
image analysis software are not compatible with such an image
compression, the JPEG 2000 image that is received by Orthanc might not
be usable by such software. Check out the [FAQ about DICOM
transcoding](https://orthanc.uclouvain.be/book/faq/transcoding.html#transcoding) for more information about converting
between transfer syntaxes over the DICOM protocol.

### C-Get: Retrieve with one single SCP

Orthanc 1.7.0 introduces support for DICOM C-Get SCP. DICOM C-Get
provides a simpler alternative to DICOM C-Move, if the *issuer* and
the *target* (as depicted in the section about [C-Move](https://orthanc.uclouvain.be/book/dicom-guide.html#dicom-move)) correspond to the same modality:

[![_images/CGet.svg](https://orthanc.uclouvain.be/book/_images/CGet.svg)](https://orthanc.uclouvain.be/book/_images/CGet.svg)

In the case of C-Get, contrarily to C-Move, the *target* modality
doesn’t need to act as a C-Store SCP: The requested data is sent
directly back to the client over the same DICOM association the C-Get
request is made on. Therefore C-Get request does not depend on
separate associations being established to move DICOM from a remove
source to a remove target. Instead C-Get “turns around” the same
connection on which the request is made, and re-uses the connection to
receive the inbound C-Store operation.

This has advantage of simplifying the design of the SCU (only one
DICOM server is needed in the *source* modality), and to ease the
network configuration (instead of being bidirectional as in
query/retrieve through C-Move, C-Get is unidirectional from *issuer*
to *source*, which simplifies firewall rules). Nevertheless, C-Get is
less generic than C-Move and less often encountered in clinical PACS
workflow. It is more often used by DICOM viewers. Also note that
[DICOMweb WADO-RS](https://orthanc.uclouvain.be/book/plugins/dicomweb.html#dicomweb) is designed for the same kind of
use cases than C-Get.

For a complete description of the C-Get DICOM Request and a review of
the advantages of C-Get over C-Move, have a look at [David Clunie’s
dedicated blog post](http://dclunie.blogspot.be/2016/05/to-c-move-is-human-to-c-get-divine.html).

In practice, to retrieve DICOM instances using C-Get, you must provide
one ore more of the unique key attributes (`PatientID`,
`StudyInstanceUID`, `SeriesInstanceUID` or
`SOPInstanceUID`). This information can for instance be retrieved
through a [C-Find request](https://orthanc.uclouvain.be/book/dicom-guide.html#dicom-find). As an example, let us
consider the following minimalist [Orthanc configuration](https://orthanc.uclouvain.be/book/users/configuration.html#configuration):

```
{
  "DicomModalities" : {
    "getscu" : [ "GETSCU", "localhost", 2000 ]
  }
}
```

Given this configuration, here is a sample command-line to call the
C-Get SCP of Orthanc using the [DCMTK](https://support.dcmtk.org/docs/dcmconv.html) toolkit, given some
known `StudyInstanceUID`:

```
$ getscu -v localhost 4242 -aec ORTHANC -k "0008,0052=STUDY" -k "0020,000d=1.2.840.113543.6.6.4.7.64067529866380271256212683512383713111129"
```

*Note:* Orthanc only implements C-Get as a
service class provider (SCP) since version 1.7.0.
Using C-Get as a service class user (SCU) is only supported since Orthanc version 1.12.6.

### Using HTTP instead of the DICOM protocol

We conclude this brief overview of DICOM by insisting on the fact that
the **DICOM protocol inherently targets the Intranet** of a single
hospital, not the Internet or the cloud. This protocol might be
blocked by outbound firewalls, and there is no convention ensuring
that the AETs are globally unique across all the
hospitals. Furthermore, even though [Orthanc supports DICOM TLS
encryption](https://orthanc.uclouvain.be/book/faq/dicom-tls.html#dicom-tls), this feature is rarely enabled within
hospitals.

Depending on your application, you might therefore want to leverage
the **HTTP protocol** in the context of DICOM. Such Web-based
protocols are probably more familiar to physicians/physicists/software
engineers, are easier to work with, can be transparently encrypted
(**HTTPS**), and are compatible with multiple-hospital scenarios. To
this end, you have two possibilities:

1. Resort to the [Orthanc peer](https://orthanc.uclouvain.be/book/faq/features.html#peers) mechanism. Because each
   Orthanc server comes with its built-in [REST API](https://orthanc.uclouvain.be/book/users/rest.html#rest),
   remote systems can obtain a full programmatic control over the
   content of Orthanc. This access can be secured by HTTP
   authentication and [SSL encryption](https://orthanc.uclouvain.be/book/faq/https.html#https). The [Orthanc
   Explorer](https://orthanc.uclouvain.be/book/users/cookbook.html#orthanc-explorer) interface can transparently use this
   peer mechanism to send DICOM files over HTTP(S).
2. Resort to the [DICOMweb standard](https://www.dicomstandard.org/using/dicomweb), that is an extension
   to the DICOM standard specifying how to access the content of a
   remote DICOM server through HTTP(S). Because the peer mechanism is
   bound to Orthanc, DICOMweb offers a less expressive, but more
   generic access to remote servers. Importantly, a [DICOMweb plugin
   to Orthanc](https://www.orthanc-server.com/static.php?page=dicomweb) is
   freely available.
